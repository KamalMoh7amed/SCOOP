using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

/// The door a participant reaches from the quiz link or its printed QR. No account, no token to log in with:
/// the email they registered with opens one live session, and the attempt token keeps it for the round.
[ApiController, Route("api/q")]
public class PublicQuizController(PublicQuizService publicQuiz) : ApiControllerBase
{
    [HttpGet("{code}")]
    public async Task<IActionResult> Info(string code) => ToResult(await publicQuiz.Info(code));

    [HttpPost("{code}/enter"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Enter(string code, EnterQuizDto dto) => ToResult(await publicQuiz.Enter(code, dto));

    [HttpGet("{code}/state")]
    public async Task<IActionResult> State(string code, [FromQuery] string token) => ToResult(await publicQuiz.State(code, token));

    [HttpPost("{code}/answer"), EnableRateLimiting("quiz")]
    public async Task<IActionResult> Answer(string code, [FromQuery] string token, AnswerDto dto) => ToResult(await publicQuiz.Answer(code, token, dto));

    [HttpPost("{code}/heartbeat")]
    public async Task<IActionResult> Heartbeat(string code, [FromQuery] string token) => ToResult(await publicQuiz.Heartbeat(code, token));

    [HttpPost("{code}/leave")]
    public async Task<IActionResult> Leave(string code, [FromQuery] string token) => ToResult(await publicQuiz.Leave(code, token));
}
