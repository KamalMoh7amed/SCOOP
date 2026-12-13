namespace Scope.Domain.Entities;

public class Quiz
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Title { get; set; } = "";
    public bool IsOpen { get; set; }
    public bool ResultsPublished { get; set; }
    /// Short public code that makes the quiz reachable from a link or a printed QR, no login needed.
    public string? PublicCode { get; set; }
    /// When true the public page asks for the email the person registered with before it lets them in.
    public bool RequiresEmail { get; set; } = true;
    public List<Question> Questions { get; set; } = new();
}
