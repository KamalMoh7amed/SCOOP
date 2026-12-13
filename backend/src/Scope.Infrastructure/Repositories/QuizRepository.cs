using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class QuizRepository(ScopeDb db) : IQuizRepository
{
    public Task<Quiz?> FindAsync(int quizId) =>
        db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.Id == quizId);

    public Task<List<Quiz>> ListByEventReadOnlyAsync(int eventId) =>
        db.Quizzes.AsNoTracking().Include(q => q.Questions).Where(q => q.EventId == eventId).OrderBy(q => q.Id).ToListAsync();

    public Task<List<Quiz>> ListByEventsReadOnlyAsync(IReadOnlyCollection<int> eventIds) =>
        db.Quizzes.AsNoTracking().Include(q => q.Questions).Where(q => eventIds.Contains(q.EventId)).ToListAsync();

    public Task<List<Quiz>> ListOpenByEventsAsync(IReadOnlyCollection<int> eventIds) =>
        db.Quizzes.AsNoTracking().Where(q => q.IsOpen && eventIds.Contains(q.EventId)).OrderBy(q => q.Id).ToListAsync();

    public Task<bool> HasAttemptsAsync(int quizId) => db.Attempts.AnyAsync(a => a.QuizId == quizId);

    public Task<Question?> FindQuestionAsync(int questionId) => db.Questions.FindAsync(questionId).AsTask();

    public Task<QuizAttempt?> FindAttemptAsync(int quizId, int userId) =>
        db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quizId && x.UserId == userId);

    public Task<Quiz?> FindByPublicCodeAsync(string code) =>
        db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.PublicCode == code);

    public Task<QuizAttempt?> FindAttemptByTokenAsync(int quizId, string token) =>
        db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quizId && x.Token == token);

    public Task<QuizAttempt?> FindAttemptByRegistrationAsync(int quizId, int registrationId) =>
        db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quizId && x.RegistrationId == registrationId);

    public void AddEntryLog(QuizEntryLog log) => db.QuizEntryLogs.Add(log);

    public Task<List<QuizEntryLog>> ListEntryLogsAsync(int quizId, int take) =>
        db.QuizEntryLogs.AsNoTracking().Where(x => x.QuizId == quizId).OrderByDescending(x => x.At).Take(take).ToListAsync();

    public Task<List<QuizAttempt>> ListAttemptsByEventAsync(int eventId) =>
        db.Attempts.AsNoTracking().Where(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId)).ToListAsync();

    public Task<List<QuizAttempt>> ListAttemptsByQuizAsync(int quizId) =>
        db.Attempts.AsNoTracking().Where(a => a.QuizId == quizId).ToListAsync();

    public Task<List<QuizAttempt>> ListAttemptsByUserAsync(int userId) =>
        db.Attempts.AsNoTracking().Where(a => a.UserId == userId).ToListAsync();

    public void Add(Quiz quiz) => db.Quizzes.Add(quiz);
    public void Add(QuizAttempt attempt) => db.Attempts.Add(attempt);
    public void Remove(Quiz quiz) => db.Quizzes.Remove(quiz);

    public async Task<bool> IncrementExitCountAsync(int quizId, int userId) =>
        await db.Attempts.Where(x => x.QuizId == quizId && x.UserId == userId && x.FinishedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExitCount, x => x.ExitCount + 1)) > 0;

    public async Task<int> MarkUnfinishedAsLeftAsync(int quizId, DateTime now) =>
        await db.Attempts.Where(x => x.QuizId == quizId && x.FinishedAt == null && x.LeftAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeftAt, now));

    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
