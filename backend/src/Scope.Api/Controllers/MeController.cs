using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController]
public class MeController(QuizService quizzes, IUserRepository users) : ApiControllerBase
{
    [HttpGet("api/me/events"), Authorize]
    public async Task<IActionResult> MyEvents() => Ok(await quizzes.MyEvents(User.UserId()));

    [HttpGet("api/me"), Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await users.FindByIdAsync(User.UserId());
        return user is null ? NotFound() : Ok(new ProfileDto(user.Name, user.Email));
    }

    [HttpPut("api/me"), Authorize]
    public async Task<IActionResult> UpdateProfile(UpdateProfileDto dto)
    {
        var user = await users.FindByIdAsync(User.UserId());
        if (user is null) return NotFound();
        var name = (dto.Name ?? "").Trim();
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        if (name.Length is 0 or > 120 || !System.Net.Mail.MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || mail.Length > 200)
            return BadRequest(new { error = "Name and a valid email are required" });
        var other = await users.FindByEmailAsync(mail);
        if (other is not null && other.Id != user.Id) return Conflict(new { error = "This email is used by another account" });
        user.Name = name; user.Email = mail;
        await users.SaveChangesAsync();
        return Ok(new ProfileDto(user.Name, user.Email));
    }

    [HttpPost("api/me/password"), Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto)
    {
        var user = await users.FindByIdAsync(User.UserId());
        if (user is null) return NotFound();
        if (!PasswordHasher.Verify(dto.CurrentPassword ?? "", user.PasswordHash ?? "", out var needsRehash) || user.PasswordHash is null)
            return BadRequest(new { error = "Current password is wrong" });
        if (!PasswordPolicy.IsValid(dto.NewPassword, out var why)) return BadRequest(new { error = "Password " + why });
        user.PasswordHash = PasswordHasher.Hash(dto.NewPassword);
        await users.SaveChangesAsync();
        return Ok(new MessageDto("Password changed"));
    }
}
