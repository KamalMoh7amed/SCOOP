using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Api.Services;

namespace Scope.Api.Controllers;

public record LoginDto(string Email, string Password);
public record SetPasswordDto(string Token, string Password);

[ApiController, Route("api/auth"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
public class AuthController(ScopeDb db, TokenService tokens) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null || !PasswordHasher.Verify(dto.Password, user.PasswordHash))
            return Unauthorized(new { error = "Invalid email or password" });
        return Ok(new { token = tokens.Create(user), role = user.Role.ToString(), email = user.Email });
    }

    [HttpPost("set-password")]
    public async Task<IActionResult> SetPassword(SetPasswordDto dto)
    {
        if (dto.Password.Length < 8) return BadRequest(new { error = "Password must be at least 8 characters" });
        var user = await db.Users.FirstOrDefaultAsync(u => u.SetupToken == dto.Token);
        if (user is null || user.SetupTokenExpiresAt < DateTime.UtcNow)
            return BadRequest(new { error = "Link is invalid or expired" });
        user.PasswordHash = PasswordHasher.Hash(dto.Password);
        user.SetupToken = null;
        user.SetupTokenExpiresAt = null;
        await db.SaveChangesAsync();
        return Ok(new { token = tokens.Create(user), role = user.Role.ToString(), email = user.Email });
    }
}
