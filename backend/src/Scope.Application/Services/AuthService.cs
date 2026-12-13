using Microsoft.Extensions.Options;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;

namespace Scope.Application.Services;

public class AuthService(IUserRepository users, TokenService tokens, IEmailSender email, IOptions<AppOptions> app)
{
    static readonly string DummyHash = PasswordHasher.Hash("dummy-password-1");
    const int MaxFailures = 8;
    static readonly TimeSpan Lock = TimeSpan.FromMinutes(10);

    public async Task<ServiceResult<AuthTokenDto>> Login(LoginDto dto)
    {
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        var user = await users.FindByEmailAsync(mail);
        if (user?.LockedUntil > DateTime.UtcNow)
            return ServiceResult<AuthTokenDto>.TooManyRequests("Too many failed attempts. Try again in a few minutes.");
        // always run one hash so response time does not reveal whether the email exists
        var needsRehash = false;
        var ok = PasswordHasher.Verify(dto.Password ?? "", user?.PasswordHash ?? DummyHash, out needsRehash) && user?.PasswordHash is not null;
        if (!ok)
        {
            if (user is not null)
            {
                user.FailedLogins++;
                if (user.FailedLogins >= MaxFailures) { user.LockedUntil = DateTime.UtcNow.Add(Lock); user.FailedLogins = 0; }
                await users.SaveChangesAsync();
            }
            return ServiceResult<AuthTokenDto>.Unauthorized("Invalid email or password");
        }
        user!.FailedLogins = 0; user.LockedUntil = null;
        if (needsRehash) user.PasswordHash = PasswordHasher.Hash(dto.Password!); // transparently upgrade old hashes
        await users.SaveChangesAsync();
        return ServiceResult<AuthTokenDto>.Ok(new AuthTokenDto(tokens.Create(user), user.Role.ToString(), user.Email, user.Name));
    }

    public async Task<ServiceResult<AuthTokenDto>> Signup(SignupDto dto)
    {
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        var name = (dto.Name ?? "").Trim();
        if (name.Length is 0 or > 120 || !System.Net.Mail.MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || mail.Length > 200)
            return ServiceResult<AuthTokenDto>.BadRequest("Name and a valid email are required");
        if (!PasswordPolicy.IsValid(dto.Password, out var why)) return ServiceResult<AuthTokenDto>.BadRequest("Password " + why);
        var existing = await users.FindByEmailAsync(mail);
        if (existing is not null && existing.PasswordHash is not null) return ServiceResult<AuthTokenDto>.Conflict("This email already has an account. Log in or reset your password.");
        var user = existing ?? new AppUser { Email = mail, Role = Role.User };
        user.Name = name; user.PasswordHash = PasswordHasher.Hash(dto.Password);
        user.SetupToken = null; user.SetupTokenExpiresAt = null;
        if (existing is null) await users.AddAsync(user);
        await users.SaveChangesAsync();
        return ServiceResult<AuthTokenDto>.Ok(new AuthTokenDto(tokens.Create(user), user.Role.ToString(), user.Email, user.Name));
    }

    public async Task<ServiceResult<AuthTokenDto>> SetPassword(SetPasswordDto dto)
    {
        if (!PasswordPolicy.IsValid(dto.Password, out var why)) return ServiceResult<AuthTokenDto>.BadRequest("Password " + why);
        if (string.IsNullOrEmpty(dto.Token)) return ServiceResult<AuthTokenDto>.BadRequest("Link is invalid or expired");
        var hash = TokenService.HashToken(dto.Token);
        var user = await users.FindBySetupTokenAsync(hash);
        if (user is null || user.SetupTokenExpiresAt < DateTime.UtcNow) return ServiceResult<AuthTokenDto>.BadRequest("Link is invalid or expired");
        user.PasswordHash = PasswordHasher.Hash(dto.Password);
        user.SetupToken = null; user.SetupTokenExpiresAt = null; user.FailedLogins = 0; user.LockedUntil = null;
        await users.SaveChangesAsync();
        return ServiceResult<AuthTokenDto>.Ok(new AuthTokenDto(tokens.Create(user), user.Role.ToString(), user.Email, user.Name));
    }

    /// Lets the set-password page show the locked email for a valid link.
    public async Task<ServiceResult<SetupInfoDto>> SetupInfo(string? token)
    {
        if (string.IsNullOrEmpty(token)) return ServiceResult<SetupInfoDto>.BadRequest("Link is invalid or expired");
        var user = await users.FindBySetupTokenAsync(TokenService.HashToken(token));
        if (user is null || user.SetupTokenExpiresAt < DateTime.UtcNow) return ServiceResult<SetupInfoDto>.BadRequest("Link is invalid or expired");
        return ServiceResult<SetupInfoDto>.Ok(new SetupInfoDto(user.Name, user.Email));
    }

    // Always answers the same, so it can't be used to find out who is registered.
    public async Task<ServiceResult<MessageDto>> Forgot(ForgotDto dto)
    {
        var mail = (dto.Email ?? "").Trim().ToLowerInvariant();
        var user = await users.FindByEmailAsync(mail);
        if (user is not null && user.Role == Role.User)
        {
            var raw = TokenService.NewSetupToken();
            user.SetupToken = TokenService.HashToken(raw);
            user.SetupTokenExpiresAt = DateTime.UtcNow.AddHours(2);
            await users.SaveChangesAsync();
            var link = $"{app.Value.FrontendUrl}/set-password?token={raw}";
            await email.SendAsync(user.Email, "Reset your password", $"<p><a href=\"{link}\">Choose a new password</a>. The link works for 2 hours.</p>");
        }
        return ServiceResult<MessageDto>.Ok(new MessageDto("If this email has an account, a reset link was sent."));
    }
}
