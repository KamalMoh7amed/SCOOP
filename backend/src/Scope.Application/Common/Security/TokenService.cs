using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scope.Domain.Entities;

namespace Scope.Application.Common.Security;

public class TokenService(IOptions<JwtOptions> opt)
{
    public string Create(AppUser u)
    {
        var o = opt.Value;
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(o.Issuer, o.Issuer,
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, u.Id.ToString(CultureInfo.InvariantCulture)),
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
