using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController, Route("api/auth"), EnableRateLimiting("auth")]
public class AuthController(AuthService auth) : ApiControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto) => ToResult(await auth.Login(dto));

    [HttpPost("set-password")]
    public async Task<IActionResult> SetPassword(SetPasswordDto dto) => ToResult(await auth.SetPassword(dto));

    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotDto dto) => ToResult(await auth.Forgot(dto));
}
