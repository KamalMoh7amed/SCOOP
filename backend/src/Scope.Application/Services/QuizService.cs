using System.Text.Json;
using Scope.Application.Common;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Domain.Services;

namespace Scope.Application.Services;

public class QuizService(IQuizRepository quizzes, IEventRepository events, IRegistrationRepository registrations)
{
    // ---- Admin ----
    public async Task<ServiceResult<AdminQuizDto>> AdminGet(int eventId)
    {
        var quiz = await quizzes.FindByEventReadOnlyAsync(eventId);
        if (quiz is null) return ServiceResult<AdminQuizDto>.Ok(null);
        return ServiceResult<AdminQuizDto>.Ok(new AdminQuizDto(quiz.Title,
            quiz.Questions.OrderBy(q => q.Order)
                .Select(q => new AdminQuestionDto(q.Text, JsonSerializer.Deserialize<List<string>>(q.OptionsJson), q.CorrectIndex, q.Seconds)).ToList()));
    }

    public async Task<ServiceResult<IdDto>> Save(int eventId, QuizDto dto)
    {
        if (!await events.ExistsAsync(eventId)) return ServiceResult<IdDto>.NotFound();
        for (var i = 0; i < dto.Questions.Count; i++)
        {
            var q = dto.Questions[i];
            if (string.IsNullOrWhiteSpace(q.Text) || q.Options.Count < 2 || q.CorrectIndex < 0 || q.CorrectIndex >= q.Options.Count || q.Seconds < 5)
                return ServiceResult<IdDto>.BadRequest($"Question {i + 1} is invalid (need text, 2+ options, valid correct answer, 5+ seconds)");
        }
        if (await quizzes.HasAttemptsForEventAsync(eventId))
            return ServiceResult<IdDto>.Conflict("Quiz already has attempts and can't be changed");
        var quiz = await quizzes.FindByEventAsync(eventId);
        if (quiz is null) { quiz = new Quiz { EventId = eventId }; quizzes.Add(quiz); }
        quiz.Title = dto.Title;
        quiz.Questions.Clear();
        quiz.Questions.AddRange(dto.Questions.Select((q, i) => new Question
        { Order = i, Text = q.Text, OptionsJson = JsonSerializer.Serialize(q.Options), CorrectIndex = q.CorrectIndex, Seconds = q.Seconds }));
        await quizzes.SaveChangesAsync();
        return ServiceResult<IdDto>.Ok(new IdDto(quiz.Id));
    }

    public async Task<ServiceResult> Remove(int eventId)
    {
        var quiz = await quizzes.FindByEventPlainAsync(eventId);
        if (quiz is not null)
        {
            quizzes.Remove(quiz);
            await quizzes.SaveChangesAsync();
        }
        return ServiceResult.Ok();
    }

    // ---- Participant (accepted users) ----
    public async Task<List<MyEventDto>> MyEvents(int userId) =>
        (await registrations.ListAcceptedByUserAsync(userId))
        .Select(r => new MyEventDto(r.EventId, r.Name, r.LogoUrl, r.HasQuiz)).ToList();

    async Task<(Quiz? quiz, Registration? reg)> Context(int eventId, int userId)
    {
        var reg = await registrations.FindAcceptedAsync(eventId, userId);
        var quiz = await quizzes.FindByEventAsync(eventId);
        return (quiz, reg);
    }

    public async Task<ServiceResult<QuizStateDto>> Start(int eventId, int userId)
    {
        var (quiz, reg) = await Context(eventId, userId);
        if (quiz is null || reg is null || quiz.Questions.Count == 0) return ServiceResult<QuizStateDto>.NotFound();
        var ordered = quiz.Questions.OrderBy(q => q.Order).ToList();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null)
        {
            a = new QuizAttempt { QuizId = quiz.Id, UserId = userId, RegistrationId = reg.Id };
            quizzes.Add(a);
        }
        QuizEngine.Advance(a, ordered, DateTime.UtcNow);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(State(a, quiz, DateTime.UtcNow));
    }

    public async Task<ServiceResult<QuizStateDto>> GetState(int eventId, int userId)
    {
        var (quiz, reg) = await Context(eventId, userId);
        if (quiz is null || reg is null) return ServiceResult<QuizStateDto>.NotFound();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null) return ServiceResult<QuizStateDto>.NotFound();
        if (QuizEngine.Advance(a, quiz.Questions.OrderBy(q => q.Order).ToList(), DateTime.UtcNow)) await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(State(a, quiz, DateTime.UtcNow));
    }

    public async Task<ServiceResult<QuizStateDto>> Answer(int eventId, int userId, AnswerDto dto)
    {
        var (quiz, reg) = await Context(eventId, userId);
        if (quiz is null || reg is null) return ServiceResult<QuizStateDto>.NotFound();
        var a = await quizzes.FindAttemptAsync(quiz.Id, userId);
        if (a is null) return ServiceResult<QuizStateDto>.NotFound();
        var target = quiz.Questions.FirstOrDefault(q => q.Id == dto.QuestionId);
        if (target is not null && (dto.SelectedIndex < 0 || dto.SelectedIndex >= JsonSerializer.Deserialize<List<string>>(target.OptionsJson)!.Count))
            return ServiceResult<QuizStateDto>.BadRequest("Invalid option");
        QuizEngine.Answer(a, quiz.Questions.OrderBy(q => q.Order).ToList(), dto.QuestionId, dto.SelectedIndex, DateTime.UtcNow);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(State(a, quiz, DateTime.UtcNow));
    }

    public async Task<ServiceResult<ExitResultDto>> Exit(int eventId, int userId)
    {
        var (quiz, reg) = await Context(eventId, userId);
        if (quiz is null || reg is null) return ServiceResult<ExitResultDto>.NotFound();
        var recorded = await quizzes.IncrementExitCountAsync(quiz.Id, userId);
        return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(recorded));
    }

    static QuizStateDto State(QuizAttempt a, Quiz quiz, DateTime now)
    {
        var qs = quiz.Questions.OrderBy(q => q.Order).ToList();
        if (a.FinishedAt is not null || a.CurrentIndex >= qs.Count)
        {
            var unanswered = a.Answers.Count(x => x.SelectedIndex is null) + Math.Max(0, qs.Count - a.Answers.Count);
            var correct = a.Score;
            return new QuizStateDto
            {
                Finished = true, Score = correct, Total = qs.Count, Correct = correct, Unanswered = unanswered,
                Wrong = qs.Count - correct - unanswered, Percent = qs.Count == 0 ? 0 : (int)Math.Round(100.0 * correct / qs.Count),
                ExitCount = a.ExitCount,
            };
        }
        var q = qs[a.CurrentIndex];
        var left = Math.Max(0, (int)Math.Ceiling((a.QuestionStartedAt.AddSeconds(q.Seconds) - now).TotalSeconds));
        return new QuizStateDto
        {
            Finished = false, Index = a.CurrentIndex, Total = qs.Count, SecondsLeft = left, ExitCount = a.ExitCount,
            Question = new CurrentQuestionDto(q.Id, q.Text, JsonSerializer.Deserialize<List<string>>(q.OptionsJson), q.Seconds),
        };
    }
}
