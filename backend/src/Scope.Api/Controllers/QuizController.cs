using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Domain.Entities;
using Scope.Api.Services;
using Scope.Domain.Services;

namespace Scope.Api.Controllers;

public record QuestionDto(string Text, List<string> Options, int CorrectIndex, int Seconds);
public record QuizDto(string Title, List<QuestionDto> Questions);
public record AnswerDto(int QuestionId, int SelectedIndex);

[ApiController, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("quiz")]
public class QuizController(ScopeDb db) : ControllerBase
{
    // ---- Admin ----
    [HttpGet("api/events/{eventId:int}/quiz/admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminGet(int eventId)
    {
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions).FirstOrDefaultAsync(q => q.EventId == eventId);
        if (quiz is null) return Ok(null);
        return Ok(new
        {
            quiz.Title,
            Questions = quiz.Questions.OrderBy(q => q.Order).Select(q => new
            { q.Text, Options = JsonSerializer.Deserialize<List<string>>(q.OptionsJson), q.CorrectIndex, q.Seconds }),
        });
    }

    [HttpPut("api/events/{eventId:int}/quiz"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Save(int eventId, QuizDto dto)
    {
        if (!await db.Events.AnyAsync(e => e.Id == eventId)) return NotFound();
        for (var i = 0; i < dto.Questions.Count; i++)
        {
            var q = dto.Questions[i];
            if (string.IsNullOrWhiteSpace(q.Text) || q.Options.Count < 2 || q.CorrectIndex < 0 || q.CorrectIndex >= q.Options.Count || q.Seconds < 5)
                return BadRequest(new { error = $"Question {i + 1} is invalid (need text, 2+ options, valid correct answer, 5+ seconds)" });
        }
        if (await db.Attempts.AnyAsync(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId)))
            return Conflict(new { error = "Quiz already has attempts and can't be changed" });
        var quiz = await db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.EventId == eventId);
        if (quiz is null) { quiz = new Quiz { EventId = eventId }; db.Quizzes.Add(quiz); }
        quiz.Title = dto.Title;
        quiz.Questions.Clear();
        quiz.Questions.AddRange(dto.Questions.Select((q, i) => new Question
        { Order = i, Text = q.Text, OptionsJson = JsonSerializer.Serialize(q.Options), CorrectIndex = q.CorrectIndex, Seconds = q.Seconds }));
        await db.SaveChangesAsync();
        return Ok(new { quiz.Id });
    }

    [HttpDelete("api/events/{eventId:int}/quiz"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Remove(int eventId)
    {
        var quiz = await db.Quizzes.FirstOrDefaultAsync(q => q.EventId == eventId);
        if (quiz is null) return NoContent();
        db.Quizzes.Remove(quiz);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ---- Participant (accepted users) ----
    async Task<(Quiz? quiz, Registration? reg)> Context(int eventId)
    {
        var uid = User.UserId();
        var reg = await db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.UserId == uid && r.Status == RegistrationStatus.Accepted);
        var quiz = await db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.EventId == eventId);
        return (quiz, reg);
    }

    [HttpGet("api/me/events"), Authorize]
    public async Task<IActionResult> MyEvents()
    {
        var uid = User.UserId();
        return Ok(await db.Registrations.AsNoTracking().Where(r => r.UserId == uid && r.Status == RegistrationStatus.Accepted)
            .Select(r => new { EventId = r.EventId, r.Event!.Name, r.Event.LogoUrl, HasQuiz = db.Quizzes.Any(q => q.EventId == r.EventId) }).ToListAsync());
    }

    object State(QuizAttempt a, Quiz quiz, DateTime now)
    {
        var qs = quiz.Questions.OrderBy(q => q.Order).ToList();
        if (a.FinishedAt is not null || a.CurrentIndex >= qs.Count)
        {
            var unanswered = a.Answers.Count(x => x.SelectedIndex is null) + Math.Max(0, qs.Count - a.Answers.Count);
            var correct = a.Score;
            return new
            {
                finished = true, score = correct, total = qs.Count, correct, unanswered,
                wrong = qs.Count - correct - unanswered, percent = qs.Count == 0 ? 0 : (int)Math.Round(100.0 * correct / qs.Count),
                exitCount = a.ExitCount,
            };
        }
        var q = qs[a.CurrentIndex];
        var left = Math.Max(0, (int)Math.Ceiling((a.QuestionStartedAt.AddSeconds(q.Seconds) - now).TotalSeconds));
        return new
        {
            finished = false, index = a.CurrentIndex, total = qs.Count, secondsLeft = left, exitCount = a.ExitCount,
            question = new { q.Id, q.Text, options = JsonSerializer.Deserialize<List<string>>(q.OptionsJson), q.Seconds },
        };
    }

    [HttpPost("api/events/{eventId:int}/quiz/start"), Authorize]
    public async Task<IActionResult> Start(int eventId)
    {
        var (quiz, reg) = await Context(eventId);
        if (quiz is null || reg is null || quiz.Questions.Count == 0) return NotFound();
        var ordered = quiz.Questions.OrderBy(q => q.Order).ToList();
        var a = await db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quiz.Id && x.UserId == User.UserId());
        if (a is null)
        {
            a = new QuizAttempt { QuizId = quiz.Id, UserId = User.UserId(), RegistrationId = reg.Id };
            db.Attempts.Add(a);
        }
        QuizEngine.Advance(a, ordered, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return Ok(State(a, quiz, DateTime.UtcNow));
    }

    [HttpGet("api/events/{eventId:int}/quiz/state"), Authorize]
    public async Task<IActionResult> GetState(int eventId)
    {
        var (quiz, reg) = await Context(eventId);
        if (quiz is null || reg is null) return NotFound();
        var a = await db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quiz.Id && x.UserId == User.UserId());
        if (a is null) return NotFound();
        if (QuizEngine.Advance(a, quiz.Questions.OrderBy(q => q.Order).ToList(), DateTime.UtcNow)) await db.SaveChangesAsync();
        return Ok(State(a, quiz, DateTime.UtcNow));
    }

    [HttpPost("api/events/{eventId:int}/quiz/answer"), Authorize]
    public async Task<IActionResult> Answer(int eventId, AnswerDto dto)
    {
        var (quiz, reg) = await Context(eventId);
        if (quiz is null || reg is null) return NotFound();
        var a = await db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quiz.Id && x.UserId == User.UserId());
        if (a is null) return NotFound();
        var target = quiz.Questions.FirstOrDefault(q => q.Id == dto.QuestionId);
        if (target is not null && (dto.SelectedIndex < 0 || dto.SelectedIndex >= JsonSerializer.Deserialize<List<string>>(target.OptionsJson)!.Count))
            return BadRequest(new { error = "Invalid option" });
        QuizEngine.Answer(a, quiz.Questions.OrderBy(q => q.Order).ToList(), dto.QuestionId, dto.SelectedIndex, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return Ok(State(a, quiz, DateTime.UtcNow));
    }

    [HttpPost("api/events/{eventId:int}/quiz/exit"), Authorize]
    public async Task<IActionResult> Exit(int eventId)
    {
        var (quiz, reg) = await Context(eventId);
        if (quiz is null || reg is null) return NotFound();
        var uid = User.UserId();
        var n = await db.Attempts.Where(x => x.QuizId == quiz.Id && x.UserId == uid && x.FinishedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExitCount, x => x.ExitCount + 1));
        return Ok(new { recorded = n > 0 });
    }
}
