namespace Scope.Domain.Entities;

public class Question
{
    public int Id { get; set; }
    public int QuizId { get; set; }
    public int Order { get; set; }
    public string Text { get; set; } = "";
    public string? ImageUrl { get; set; }
    public string OptionsJson { get; set; } = "[]"; // string[]
    public int CorrectIndex { get; set; }
    public int Seconds { get; set; } = 30;
}
