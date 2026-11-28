using System.Text.Json.Serialization;

namespace Scope.Application.DTOs;

public record QuestionDto(string Text, List<string> Options, int CorrectIndex, int Seconds);
public record QuizDto(string Title, List<QuestionDto> Questions);
public record AnswerDto(int QuestionId, int SelectedIndex);

public record AdminQuestionDto(string Text, List<string>? Options, int CorrectIndex, int Seconds);
public record AdminQuizDto(string Title, List<AdminQuestionDto> Questions);

public record MyEventDto(int EventId, string Name, string? LogoUrl, bool HasQuiz);
public record CurrentQuestionDto(int Id, string Text, List<string>? Options, int Seconds);
public record ExitResultDto(bool Recorded);

/// One shape for both states; null members are omitted so in-progress and finished payloads stay distinct.
public class QuizStateDto
{
    public bool Finished { get; init; }
    public int Total { get; init; }
    public int ExitCount { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Score { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Correct { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Unanswered { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Wrong { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Percent { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Index { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SecondsLeft { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CurrentQuestionDto? Question { get; init; }
}
