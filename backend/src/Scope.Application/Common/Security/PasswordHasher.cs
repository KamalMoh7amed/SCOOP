using System.Globalization;
using System.Security.Cryptography;

namespace Scope.Application.Common.Security;

/// PBKDF2-SHA256 password hashing. Stored format: "v2.{iterations}.{salt}.{hash}".
/// Legacy "{salt}.{hash}" values (100k iterations) still verify and are flagged for upgrade on next login.
public static class PasswordHasher
{
    const int CurrentIterations = 600_000; // OWASP 2023 guidance for PBKDF2-HMAC-SHA256
    const int LegacyIterations = 100_000;
    const int SaltSize = 16;
    const int HashSize = 32;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, CurrentIterations, HashAlgorithmName.SHA256, HashSize);
        return string.Create(CultureInfo.InvariantCulture, $"v2.{CurrentIterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}");
    }

    public static bool Verify(string password, string? stored) => Verify(password, stored, out _);

    public static bool Verify(string password, string? stored, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(stored) || !TryParse(stored, out var iterations, out var salt, out var expected)) return false;
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        var ok = CryptographicOperations.FixedTimeEquals(expected, actual);
        needsRehash = ok && iterations < CurrentIterations;
        return ok;
    }

    static bool TryParse(string stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = LegacyIterations; salt = []; hash = [];
        var parts = stored.Split('.');
        try
        {
            if (parts.Length == 4 && parts[0] == "v2" && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out iterations) && iterations >= LegacyIterations)
            {
                salt = Convert.FromBase64String(parts[2]); hash = Convert.FromBase64String(parts[3]);
                return true;
            }
            if (parts.Length == 2)
            {
                salt = Convert.FromBase64String(parts[0]); hash = Convert.FromBase64String(parts[1]);
                return true;
            }
        }
        catch (FormatException) { }
        return false;
    }
}
