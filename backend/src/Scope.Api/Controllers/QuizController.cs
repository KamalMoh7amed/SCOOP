using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController, EnableRateLimiting("quiz")]
public class QuizController(QuizService quizzes) : ApiControllerBase
{
    // ---- Admin ----
    [HttpGet("api/events/{eventId:int}/quiz/admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminGet(int eventId) => ToResult(await quizzes.AdminGet(eventId));

    [HttpPut("api/events/{eventId:int}/quiz"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Save(int eventId, QuizDto dto) => ToResult(await quizzes.Save(eventId, dto));

    [HttpDelete("api/events/{eventId:int}/quiz"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Remove(int eventId) => ToNoContent(await quizzes.Remove(eventId));

    // ---- Participant (accepted users) ----
    [HttpPost("api/events/{eventId:int}/quiz/start"), Authorize]
    public async Task<IActionResult> Start(int eventId) => ToResult(await quizzes.Start(eventId, User.UserId()));

    [HttpGet("api/events/{eventId:int}/quiz/state"), Authorize]
    public async Task<IActionResult> GetState(int eventId) => ToResult(await quizzes.GetState(eventId, User.UserId()));

    [HttpPost("api/events/{eventId:int}/quiz/answer"), Authorize]
    public async Task<IActionResult> Answer(int eventId, AnswerDto dto) => ToResult(await quizzes.Answer(eventId, User.UserId(), dto));

    [HttpPost("api/events/{eventId:int}/quiz/exit"), Authorize]
    public async Task<IActionResult> Exit(int eventId) => ToResult(await quizzes.Exit(eventId, User.UserId()));
}
