using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Domain.Entities;
using Scope.Api.Services;

namespace Scope.Api.Controllers;

public record LoginDto(string Email, string Password);
public record SetPasswordDto(string Token, string Password);
public record ForgotDto(string Email);

[ApiController, Route("api/auth"), EnableRateLimiting("auth")]
public class AuthController(ScopeDb db, TokenService tokens, IEmailSender email, IConfiguration cfg) : ControllerBase
{
    static readonly string DummyHash = PasswordHasher.Hash("dummy-password-1");
    const int MaxFailures = 8;
    static readonly TimeSpan Lock = TimeSpan.FromMinutes(10);

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == mail);
        if (user?.LockedUntil > DateTime.UtcNow) return StatusCode(429, new { error = "Too many failed attempts. Try again in a few minutes." });
        // always run one hash so response time does not reveal whether the email exists
        var ok = PasswordHasher.Verify(dto.Password ?? "", user?.PasswordHash ?? DummyHash) && user?.PasswordHash is not null;
        if (!ok)
        {
            if (user is not null)
            {
                user.FailedLogins++;
                if (user.FailedLogins >= MaxFailures) { user.LockedUntil = DateTime.UtcNow.Add(Lock); user.FailedLogins = 0; }
                await db.SaveChangesAsync();
            }
            return Unauthorized(new { error = "Invalid email or password" });
        }
        user!.FailedLogins = 0; user.LockedUntil = null;
        await db.SaveChangesAsync();
        return Ok(new { token = tokens.Create(user), role = user.Role.ToString(), email = user.Email });
    }

    [HttpPost("set-password")]
    public async Task<IActionResult> SetPassword(SetPasswordDto dto)
    {
        if (!PasswordPolicy.IsValid(dto.Password, out var why)) return BadRequest(new { error = "Password " + why });
        if (string.IsNullOrEmpty(dto.Token)) return BadRequest(new { error = "Link is invalid or expired" });
        var hash = TokenService.HashToken(dto.Token);
        var user = await db.Users.FirstOrDefaultAsync(u => u.SetupToken == hash);
        if (user is null || user.SetupTokenExpiresAt < DateTime.UtcNow) return BadRequest(new { error = "Link is invalid or expired" });
        user.PasswordHash = PasswordHasher.Hash(dto.Password);
        user.SetupToken = null; user.SetupTokenExpiresAt = null; user.FailedLogins = 0; user.LockedUntil = null;
        await db.SaveChangesAsync();
        return Ok(new { token = tokens.Create(user), role = user.Role.ToString(), email = user.Email });
    }

    // Always answers the same, so it can't be used to find out who is registered.
    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotDto dto)
    {
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == mail && u.Role == Role.User);
        if (user is not null)
        {
            var raw = TokenService.NewSetupToken();
            user.SetupToken = TokenService.HashToken(raw);
            user.SetupTokenExpiresAt = DateTime.UtcNow.AddHours(2);
            await db.SaveChangesAsync();
            var link = $"{cfg["App:FrontendUrl"] ?? "http://localhost:5173"}/set-password?token={raw}";
            await email.SendAsync(user.Email, "Reset your password", $"<p><a href=\"{link}\">Choose a new password</a>. The link works for 2 hours.</p>");
        }
        return Ok(new { message = "If this email has an account, a reset link was sent." });
    }
}
