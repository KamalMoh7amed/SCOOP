using Scope.Application.Common;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Domain.Services;

namespace Scope.Application.Services;

/// <summary>
/// The public quiz door: a short code on a link or a printed QR, the email the person registered with,
/// and one live session per email. Every entry attempt, accepted or turned away, is written to the log.
/// </summary>
public class PublicQuizService(IQuizRepository quizzes, IRegistrationRepository registrations, QuizService quizService)
{
    /// A session with no heartbeat for this long is free again for the same email.
    public const int IdleMinutes = 30;

    async Task Log(int quizId, string email, string outcome, string? detail, int? attemptId)
    {
        quizzes.AddEntryLog(new QuizEntryLog
        {
            QuizId = quizId, Email = email, Outcome = outcome, Detail = detail, AttemptId = attemptId, At = DateTime.UtcNow,
        });
        await quizzes.SaveChangesAsync();
    }

    public async Task<ServiceResult<PublicQuizInfoDto>> Info(string code)
    {
        var quiz = await quizzes.FindByPublicCodeAsync((code ?? "").Trim().ToUpperInvariant());
        if (quiz is null) return ServiceResult<PublicQuizInfoDto>.NotFound();
        var ev = quiz.EventId;
        return ServiceResult<PublicQuizInfoDto>.Ok(new PublicQuizInfoDto(quiz.Id, quiz.Title, "", quiz.Questions.Count, quiz.IsOpen, quiz.RequiresEmail));
    }

    public async Task<ServiceResult<PublicEnterDto>> Enter(string code, EnterQuizDto dto)
    {
        var quiz = await quizzes.FindByPublicCodeAsync((code ?? "").Trim().ToUpperInvariant());
        if (quiz is null) return ServiceResult<PublicEnterDto>.NotFound();

        var email = (dto.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length < 5 || !email.Contains('@'))
        {
            await Log(quiz.Id, email, "RejectedBadEmail", null, null);
            return ServiceResult<PublicEnterDto>.BadRequest("Enter the email you registered with");
        }

        if (!quiz.IsOpen)
        {
            await Log(quiz.Id, email, "RejectedClosed", null, null);
            return ServiceResult<PublicEnterDto>.Conflict("The quiz is not open yet");
        }

        var reg = await registrations.FindAcceptedByEmailAsync(quiz.EventId, email);
        if (reg is null)
        {
            await Log(quiz.Id, email, "RejectedNotRegistered", null, null);
            return ServiceResult<PublicEnterDto>.Conflict("This email is not registered for the event");
        }

        var now = DateTime.UtcNow;
        var attempt = await quizzes.FindAttemptByRegistrationAsync(quiz.Id, reg.Id);
        if (attempt is not null && attempt.FinishedAt is not null)
        {
            await Log(quiz.Id, email, "RejectedAlreadyFinished", $"finished {attempt.FinishedAt:u}", attempt.Id);
            return ServiceResult<PublicEnterDto>.Conflict("You already finished this quiz");
        }
        if (attempt is not null && attempt.LastSeenAt is DateTime seen && now - seen < TimeSpan.FromMinutes(IdleMinutes))
        {
            var minutes = Math.Max(1, (int)Math.Ceiling((TimeSpan.FromMinutes(IdleMinutes) - (now - seen)).TotalMinutes));
            await Log(quiz.Id, email, "RejectedActiveElsewhere", $"last seen {seen:u}", attempt.Id);
            return ServiceResult<PublicEnterDto>.Conflict($"This email is already in the quiz on another device. Try again in {minutes} minutes.");
        }

        if (attempt is null)
        {
            attempt = new QuizAttempt
            {
                QuizId = quiz.Id,
                UserId = reg.UserId ?? 0,
                RegistrationId = reg.Id,
                Email = email,
                Name = reg.Name,
                StartedAt = now,
                QuestionStartedAt = now,
            };
            quizzes.Add(attempt);
        }
        else
        {
            // The previous session went quiet: hand the same attempt back, it keeps its answers and score.
            attempt.Email = email;
            attempt.Name = reg.Name;
            attempt.LeftAt = null;
        }
        attempt.Token = PublicCode.NewToken();
        attempt.LastSeenAt = now;

        var ordered = quiz.Questions.OrderBy(q => q.Order).ToList();
        QuizEngine.Advance(attempt, ordered, now);
        await quizzes.SaveChangesAsync();
        await Log(quiz.Id, email, "Entered", null, attempt.Id);

        var state = await quizService.State(attempt, quiz, now);
        return ServiceResult<PublicEnterDto>.Ok(new PublicEnterDto(attempt.Token!, reg.Name, email, state));
    }

    async Task<(Quiz? quiz, QuizAttempt? attempt)> Context(string code, string token)
    {
        var quiz = await quizzes.FindByPublicCodeAsync((code ?? "").Trim().ToUpperInvariant());
        if (quiz is null || string.IsNullOrWhiteSpace(token)) return (null, null);
        var attempt = await quizzes.FindAttemptByTokenAsync(quiz.Id, token.Trim());
        return (quiz, attempt);
    }

    public async Task<ServiceResult<QuizStateDto>> State(string code, string token)
    {
        var (quiz, attempt) = await Context(code, token);
        if (quiz is null || attempt is null) return ServiceResult<QuizStateDto>.NotFound();
        var now = DateTime.UtcNow;
        attempt.LastSeenAt = now;
        if (attempt.FinishedAt is null && attempt.LeftAt is not null)
        {
            await quizzes.SaveChangesAsync();
            return ServiceResult<QuizStateDto>.Ok(QuizService.ExitedState(attempt, quiz));
        }
        QuizEngine.Advance(attempt, quiz.Questions.OrderBy(q => q.Order).ToList(), now);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(await quizService.State(attempt, quiz, now));
    }

    public async Task<ServiceResult<QuizStateDto>> Answer(string code, string token, AnswerDto dto)
    {
        var (quiz, attempt) = await Context(code, token);
        if (quiz is null || attempt is null) return ServiceResult<QuizStateDto>.NotFound();
        if (!quiz.IsOpen) return ServiceResult<QuizStateDto>.Conflict("The quiz is closed");
        var now = DateTime.UtcNow;
        attempt.LastSeenAt = now;
        if (attempt.FinishedAt is null) attempt.LeftAt = null;
        QuizEngine.Answer(attempt, quiz.Questions.OrderBy(q => q.Order).ToList(), dto.QuestionId, dto.SelectedIndex, now);
        await quizzes.SaveChangesAsync();
        return ServiceResult<QuizStateDto>.Ok(await quizService.State(attempt, quiz, now));
    }

    /// Called while the participant is still on the page; keeps the session alive without changing anything.
    public async Task<ServiceResult> Heartbeat(string code, string token)
    {
        var (quiz, attempt) = await Context(code, token);
        if (quiz is null || attempt is null) return ServiceResult.NotFound();
        if (attempt.FinishedAt is null) attempt.LastSeenAt = DateTime.UtcNow;
        await quizzes.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<ExitResultDto>> Leave(string code, string token)
    {
        var (quiz, attempt) = await Context(code, token);
        if (quiz is null || attempt is null) return ServiceResult<ExitResultDto>.NotFound();
        if (attempt.FinishedAt is not null) return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(false));
        if (attempt.LeftAt is null) attempt.LeftAt = DateTime.UtcNow;
        attempt.LastSeenAt = DateTime.UtcNow;
        await quizzes.SaveChangesAsync();
        return ServiceResult<ExitResultDto>.Ok(new ExitResultDto(true));
    }
}
