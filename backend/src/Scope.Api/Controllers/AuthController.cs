using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController, Route("api/auth"), EnableRateLimiting("auth")]
public class AuthController(AuthService auth, RegistrationService registrations) : ApiControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto) => ToResult(await auth.Login(dto));

    [HttpPost("signup")]
    public async Task<IActionResult> Signup(SignupDto dto) => ToResult(await auth.Signup(dto));

    [HttpPost("set-password")]
    public async Task<IActionResult> SetPassword(SetPasswordDto dto) => ToResult(await auth.SetPassword(dto));

    [HttpGet("setup-info")]
    public async Task<IActionResult> SetupInfo([FromQuery] string? token) => ToResult(await auth.SetupInfo(token));

    [HttpPost("resend-link")]
    public async Task<IActionResult> ResendLink(ForgotDto dto) => ToResult(await registrations.ResendSetupLink(dto.Email));

    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotDto dto) => ToResult(await auth.Forgot(dto));
}
