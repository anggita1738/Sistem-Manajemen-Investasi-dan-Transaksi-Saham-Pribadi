using sahamin.Client.Models;
using Microsoft.JSInterop;

namespace sahamin.Client.Services;

public class AuthState
{
    public const int MaxFailedAttempts = 3;

    private readonly AuthApiClient _api;
    private readonly IJSRuntime _js;
    private int _failedAttempts = -1;

    public AuthState(AuthApiClient api, IJSRuntime js)
    {
        _api = api;
        _js = js;
    }

    public event Action? OnChange;

    public bool IsAuthenticated { get; private set; }

    public string? Username { get; private set; }

    public int FailedAttempts
    {
        get
        {
            if (_failedAttempts == -1)
            {
                _failedAttempts = GetFailedAttemptsFromStorage();
            }
            return _failedAttempts;
        }
        private set
        {
            _failedAttempts = value;
            SaveFailedAttemptsToStorage(value);
        }
    }

    public bool IsLocked => FailedAttempts >= MaxFailedAttempts;

    public async Task<ApiResponse<AuthPayload>> LoginAsync(string username, string password)
    {
        if (IsLocked)
        {
            return new ApiResponse<AuthPayload>(false, "Akun terkunci. Silakan pulihkan akun Anda.", null);
        }

        var response = await _api.LoginAsync(new LoginRequest(username, password));
        if (response.Success)
        {
            IsAuthenticated = true;
            Username = response.Data?.Username ?? username;
            FailedAttempts = 0;
        }
        else
        {
            IsAuthenticated = false;
            FailedAttempts++;
            if (response.Message != null && response.Message.Contains("terkunci", StringComparison.OrdinalIgnoreCase))
            {
                FailedAttempts = MaxFailedAttempts;
            }
        }

        Notify();
        return response;
    }

    public Task<ApiResponse<AuthPayload>> RegisterAsync(string username, string password)
    {
        return _api.RegisterAsync(new RegisterRequest(username, password));
    }

    public void SignOut()
    {
        IsAuthenticated = false;
        Username = null;
        Notify();
    }

    public void ResetLock()
    {
        FailedAttempts = 0;
        Notify();
    }

    private int GetFailedAttemptsFromStorage()
    {
        if (_js is IJSInProcessRuntime jsInProcess)
        {
            try
            {
                var val = jsInProcess.Invoke<string>("localStorage.getItem", "sahamin_failed_attempts");
                if (int.TryParse(val, out var attempts))
                {
                    return attempts;
                }
            }
            catch
            {
                // Fallback
            }
        }
        return 0;
    }

    private void SaveFailedAttemptsToStorage(int val)
    {
        if (_js is IJSInProcessRuntime jsInProcess)
        {
            try
            {
                jsInProcess.InvokeVoid("localStorage.setItem", "sahamin_failed_attempts", val.ToString());
            }
            catch
            {
                // Ignore
            }
        }
    }

    private void Notify() => OnChange?.Invoke();
}
