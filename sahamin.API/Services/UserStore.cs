using System.Security.Cryptography;

namespace sahamin.API.Services;

public class UserStore
{
    private readonly Dictionary<string, UserRecord> _users = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public UserStore()
    {
        Seed("aan", "Password123!");
        Seed("budiyono", "Password123!");
        Seed("cathline", "Password123!");
    }

    public bool Exists(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return false;
        }

        lock (_gate)
        {
            return _users.ContainsKey(username.Trim());
        }
    }

    public bool TryRegister(string username, string password, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(username))
        {
            error = "Username is required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            error = "Password is required.";
            return false;
        }

        username = username.Trim();

        if (!IsValidUsername(username))
        {
            error = "Username must be 3-40 characters.";
            return false;
        }

        if (!IsValidPassword(password))
        {
            error = "Password must be at least 6 characters.";
            return false;
        }

        lock (_gate)
        {
            if (_users.ContainsKey(username))
            {
                error = "Username already registered.";
                return false;
            }

            var (salt, hash) = PasswordHasher.Hash(password);
            _users[username] = new UserRecord(username, salt, hash, DateTime.UtcNow);
            return true;
        }
    }

    public bool TryValidateLogin(string username, string password, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            error = "Username and password are required.";
            return false;
        }

        UserRecord? record;
        lock (_gate)
        {
            if (!_users.TryGetValue(username.Trim(), out record))
            {
                error = "Invalid username or password.";
                return false;
            }

            if (record.LockedUntil.HasValue && record.LockedUntil.Value > DateTime.UtcNow)
            {
                error = "Akun terkunci karena terlalu banyak percobaan gagal.";
                return false;
            }
        }

        var isValid = PasswordHasher.Verify(password, record.Salt, record.Hash);

        lock (_gate)
        {
            if (isValid)
            {
                record.FailedAttempts = 0;
                record.LockedUntil = null;
                return true;
            }
            else
            {
                record.FailedAttempts++;
                if (record.FailedAttempts >= 3)
                {
                    // Lock for 15 minutes
                    record.LockedUntil = DateTime.UtcNow.AddMinutes(15);
                    error = "Akun terkunci karena terlalu banyak percobaan gagal.";
                }
                else
                {
                    error = "Invalid username or password.";
                }
                return false;
            }
        }
    }

    private void Seed(string username, string password)
    {
        var (salt, hash) = PasswordHasher.Hash(password);
        _users[username] = new UserRecord(username, salt, hash, DateTime.UtcNow);
    }

    private static bool IsValidUsername(string username) => username.Length is >= 3 and <= 40;

    private static bool IsValidPassword(string password) => password.Length >= 6;

    private sealed class UserRecord
    {
        public string Username { get; }
        public byte[] Salt { get; }
        public byte[] Hash { get; }
        public DateTime CreatedAt { get; }
        public int FailedAttempts { get; set; }
        public DateTime? LockedUntil { get; set; }

        public UserRecord(string username, byte[] salt, byte[] hash, DateTime createdAt)
        {
            Username = username;
            Salt = salt;
            Hash = hash;
            CreatedAt = createdAt;
        }
    }

    private static class PasswordHasher
    {
        private const int Iterations = 100_000;
        private const int KeySize = 32;

        public static (byte[] Salt, byte[] Hash) Hash(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
            return (salt, hash);
        }

        public static bool Verify(string password, byte[] salt, byte[] hash)
        {
            var computed = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
            return CryptographicOperations.FixedTimeEquals(computed, hash);
        }
    }
}
