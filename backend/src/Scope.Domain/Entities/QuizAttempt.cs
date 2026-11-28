namespace Scope.Domain.Entities;

public class QuizAttempt
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public int UserId { get; set; }
    public int RegistrationId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public int ExitCount { get; set; }
    public int CurrentIndex { get; set; }
    public DateTime QuestionStartedAt { get; set; } = DateTime.UtcNow;
    public int Score { get; set; }
    public List<AttemptAnswer> Answers { get; set; } = new();
}
