using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IQuizRepository
{
    Task<Quiz?> FindByEventAsync(int eventId);            // tracked, with questions
    Task<Quiz?> FindByEventReadOnlyAsync(int eventId);    // detached, with questions
    Task<Quiz?> FindByEventPlainAsync(int eventId);       // tracked, without questions
    Task<bool> HasAttemptsForEventAsync(int eventId);
    Task<QuizAttempt?> FindAttemptAsync(int quizId, int userId);
    Task<List<QuizAttempt>> ListAttemptsByEventAsync(int eventId);
    void Add(Quiz quiz);
    void Add(QuizAttempt attempt);
    void Remove(Quiz quiz);
    Task<bool> IncrementExitCountAsync(int quizId, int userId);
    Task SaveChangesAsync();
}
