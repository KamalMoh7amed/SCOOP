namespace Scope.Domain.Entities;

/// <summary>Every attempt to get into a quiz through its public link, including the ones turned away.</summary>
public class QuizEntryLog
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public string Email { get; set; } = "";
    public string Outcome { get; set; } = "";
    public string? Detail { get; set; }
    public int? AttemptId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
