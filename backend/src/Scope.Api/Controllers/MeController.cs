using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scope.Application.Common.Security;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController]
public class MeController(QuizService quizzes) : ApiControllerBase
{
    [HttpGet("api/me/events"), Authorize]
    public async Task<IActionResult> MyEvents() => Ok(await quizzes.MyEvents(User.UserId()));
}
