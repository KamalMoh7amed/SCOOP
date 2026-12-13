using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IQuizRepository
{
    Task<Quiz?> FindAsync(int quizId);                    // tracked, with questions
    Task<List<Quiz>> ListByEventReadOnlyAsync(int eventId); // detached, with questions
    Task<List<Quiz>> ListOpenByEventsAsync(IReadOnlyCollection<int> eventIds); // detached, open only, no questions
    Task<List<Quiz>> ListByEventsReadOnlyAsync(IReadOnlyCollection<int> eventIds); // detached, with questions
    Task<bool> HasAttemptsAsync(int quizId);
    Task<QuizAttempt?> FindAttemptAsync(int quizId, int userId);
    Task<Quiz?> FindByPublicCodeAsync(string code);                 // tracked, with questions
    Task<QuizAttempt?> FindAttemptByTokenAsync(int quizId, string token);   // tracked, with answers
    Task<QuizAttempt?> FindAttemptByRegistrationAsync(int quizId, int registrationId);
    void AddEntryLog(QuizEntryLog log);
    Task<List<QuizEntryLog>> ListEntryLogsAsync(int quizId, int take);
    Task<Question?> FindQuestionAsync(int questionId);
    Task<List<QuizAttempt>> ListAttemptsByEventAsync(int eventId);
    Task<List<QuizAttempt>> ListAttemptsByQuizAsync(int quizId);
    Task<List<QuizAttempt>> ListAttemptsByUserAsync(int userId);
    void Add(Quiz quiz);
    void Add(QuizAttempt attempt);
    void Remove(Quiz quiz);
    Task<bool> IncrementExitCountAsync(int quizId, int userId);
    /// Marks every unfinished attempt of the quiz as left (used when the admin closes the quiz).
    Task<int> MarkUnfinishedAsLeftAsync(int quizId, DateTime now);
    Task SaveChangesAsync();
}
