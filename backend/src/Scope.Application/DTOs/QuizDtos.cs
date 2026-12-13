using System.Text.Json.Serialization;

namespace Scope.Application.DTOs;

public record QuestionDto(string Text, List<string> Options, int CorrectIndex, int Seconds, string? ImageUrl);
public record QuizDto(string Title, List<QuestionDto> Questions);
public record AnswerDto(int QuestionId, int? SelectedIndex);

public record AdminQuestionDto(int Id, string Text, List<string>? Options, int CorrectIndex, int Seconds, string? ImageUrl);
public record AdminQuizDto(int Id, string Title, bool IsOpen, bool HasAttempts, bool ResultsPublished, List<AdminQuestionDto> Questions, string? PublicCode = null, bool RequiresEmail = true);
public record PublicCodeDto(string Code);
public record OpenDto(bool Open);
public record PublishDto(bool Publish);
public record ImageUrlDto(string ImageUrl);

/// <summary>
/// One row per accepted attendee. Rank, SecondsTaken and Percent are filled only for finished
/// attempts; LeftAt is the moment a participant left the quiz without finishing it.
/// State: Finished | Exited | InProgress | NotTaken.
/// </summary>
public record QuizResultRowDto(string Name, string Email, string State, int? Rank, int? Score, int Total,
    double? Percent, int? SecondsTaken, DateTime? LeftAt, int ExitCount);
public record QuizResultsDto(int QuizId, string Title, bool IsOpen, bool ResultsPublished, int QuestionCount, int FinishedCount, List<QuizResultRowDto> Rows);

public record MyQuizDto(int Id, string Title, string State, int? Score, double? Percent, int? Rank, int? Participants);
public record MyEventDto(int EventId, string Name, string? Description, string? LogoUrl, string Status, string? TicketCode,
    string? InfoDate, string? InfoPlace, string? InfoMessage, string PaymentStatus, decimal PaymentAmount,
    string? PackageName, string? PackageDescription, bool TicketEnabled, List<MyQuizDto> Quizzes);
public record CurrentQuestionDto(int Id, string Text, List<string>? Options, int Seconds, string? ImageUrl);
public record ExitResultDto(bool Recorded);

// ---- Public (link + QR, no account needed) ----
public record PublicQuizInfoDto(int QuizId, string Title, string EventName, int QuestionCount, bool IsOpen, bool RequiresEmail);
public record EnterQuizDto(string? Email, string? Name);
public record PublicEnterDto(string Token, string Name, string Email, QuizStateDto State);
public record PublicEntryLogDto(string Email, string Outcome, string? Detail, DateTime At);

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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Percent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SecondsTaken { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? MaxSeconds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Rank { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Participants { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Exited { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTime? LeftAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Index { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SecondsLeft { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CurrentQuestionDto? Question { get; init; }
}
