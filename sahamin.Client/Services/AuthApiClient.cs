using System.Net.Http.Json;
using sahamin.Client.Models;

namespace sahamin.Client.Services;

public class AuthApiClient
{
    private readonly HttpClient _http;

    public AuthApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<ApiResponse<AuthPayload>> RegisterAsync(RegisterRequest request)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/register", request);
        return await ReadResponse<AuthPayload>(response);
    }

    public async Task<ApiResponse<AuthPayload>> LoginAsync(LoginRequest request)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/login", request);
        return await ReadResponse<AuthPayload>(response);
    }

    public async Task<ApiResponse<PortfolioSummary>> GetPortfolioSummaryAsync(string username)
    {
        var encoded = Uri.EscapeDataString(username);
        using var response = await _http.GetAsync($"api/portfolio/summary/{encoded}");
        return await ReadResponse<PortfolioSummary>(response);
    }

    public async Task<ApiResponse<List<TradeDto>>> GetTradesAsync(string username)
    {
        var encoded = Uri.EscapeDataString(username);
        using var response = await _http.GetAsync($"api/trades/{encoded}");
        return await ReadResponse<List<TradeDto>>(response);
    }

    public async Task<ApiResponse<TradeDto>> CreateTradeAsync(TradeRequest request)
    {
        using var response = await _http.PostAsJsonAsync("api/trades", request);
        return await ReadResponse<TradeDto>(response);
    }

    public async Task<ApiResponse<TradeDto>> UpdateTradeAsync(int tradeId, TradeRequest request)
    {
        using var response = await _http.PutAsJsonAsync($"api/trades/{tradeId}", request);
        return await ReadResponse<TradeDto>(response);
    }

    public async Task<ApiResponse<string>> DeleteTradeAsync(int tradeId, string username)
    {
        var encoded = Uri.EscapeDataString(username);
        using var response = await _http.DeleteAsync($"api/trades/{tradeId}?username={encoded}");
        return await ReadResponse<string>(response);
    }

    private static async Task<ApiResponse<T>> ReadResponse<T>(HttpResponseMessage response)
    {
        var payload = await response.Content.ReadFromJsonAsync<ApiResponse<T>>();
        return payload ?? new ApiResponse<T>(false, "Unexpected response from server.", default);
    }
}
