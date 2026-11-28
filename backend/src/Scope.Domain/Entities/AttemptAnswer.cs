namespace Scope.Domain.Entities;

public class AttemptAnswer
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public int QuestionId { get; set; }
    public int? SelectedIndex { get; set; } // null = unanswered
    public bool IsCorrect { get; set; }
}
