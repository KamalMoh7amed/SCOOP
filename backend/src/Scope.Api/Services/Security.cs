using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Scope.Domain.Entities;

namespace Scope.Api.Services;

public static class PasswordHasher
{
    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split('.');
        if (parts.Length != 2) return false;
        var salt = Convert.FromBase64String(parts[0]);
        var expected = Convert.FromBase64String(parts[1]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

public static class PasswordPolicy
{
    public static bool IsValid(string? p, out string reason)
    {
        reason = "";
        if (p is null || p.Length < 8) reason = "must be at least 8 characters";
        else if (p.Length > 128) reason = "is too long";
        else if (!p.Any(char.IsLetter) || !p.Any(char.IsDigit)) reason = "must contain a letter and a digit";
        return reason == "";
    }
}

public class JwtOptions
{
    public string Key { get; set; } = "dev-only-change-me-dev-only-change-me-123456";
    public string Issuer { get; set; } = "scope";
    public int ExpiryMinutes { get; set; } = 480;
}

public class TokenService(Microsoft.Extensions.Options.IOptions<JwtOptions> opt)
{
    public string Create(AppUser u)
    {
        var o = opt.Value;
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(o.Issuer, o.Issuer,
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
                new Claim(ClaimTypes.Email, u.Email),
                new Claim(ClaimTypes.Role, u.Role.ToString()),
            },
            expires: DateTime.UtcNow.AddMinutes(o.ExpiryMinutes), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static string NewSetupToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    /// Only the SHA-256 of a setup/reset token is stored in the database.
    public static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public static class UserExtensions
{
    public static int UserId(this ClaimsPrincipal p) => int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
