using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class QuizRepository(ScopeDb db) : IQuizRepository
{
    public Task<Quiz?> FindByEventAsync(int eventId) =>
        db.Quizzes.Include(q => q.Questions).FirstOrDefaultAsync(q => q.EventId == eventId);

    public Task<Quiz?> FindByEventReadOnlyAsync(int eventId) =>
        db.Quizzes.AsNoTracking().Include(q => q.Questions).FirstOrDefaultAsync(q => q.EventId == eventId);

    public Task<Quiz?> FindByEventPlainAsync(int eventId) =>
        db.Quizzes.FirstOrDefaultAsync(q => q.EventId == eventId);

    public Task<bool> HasAttemptsForEventAsync(int eventId) =>
        db.Attempts.AnyAsync(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId));

    public Task<QuizAttempt?> FindAttemptAsync(int quizId, int userId) =>
        db.Attempts.Include(x => x.Answers).FirstOrDefaultAsync(x => x.QuizId == quizId && x.UserId == userId);

    public Task<List<QuizAttempt>> ListAttemptsByEventAsync(int eventId) =>
        db.Attempts.AsNoTracking().Where(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId)).ToListAsync();

    public void Add(Quiz quiz) => db.Quizzes.Add(quiz);
    public void Add(QuizAttempt attempt) => db.Attempts.Add(attempt);
    public void Remove(Quiz quiz) => db.Quizzes.Remove(quiz);

    public async Task<bool> IncrementExitCountAsync(int quizId, int userId) =>
        await db.Attempts.Where(x => x.QuizId == quizId && x.UserId == userId && x.FinishedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExitCount, x => x.ExitCount + 1)) > 0;

    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
