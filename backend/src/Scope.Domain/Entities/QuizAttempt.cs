namespace Scope.Domain.Entities;

public class QuizAttempt
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public int UserId { get; set; }
    public int RegistrationId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    /// Set when the participant leaves the quiz before answering every question: the attempt is then
    /// recorded as exited (not a submission) and excluded from the ranking.
    public DateTime? LeftAt { get; set; }
    public int ExitCount { get; set; }
    public int CurrentIndex { get; set; }
    public DateTime QuestionStartedAt { get; set; } = DateTime.UtcNow;
    public int Score { get; set; }
    /// Opaque token handed to a participant who entered through the public link instead of an account.
    public string? Token { get; set; }
    public string? Email { get; set; }
    public string? Name { get; set; }
    /// Last moment the participant was seen (heartbeat, answer, state read); drives the 30 minute idle rule.
    public DateTime? LastSeenAt { get; set; }
    public List<AttemptAnswer> Answers { get; set; } = new();
}
