using System.Text.Json.Serialization;

namespace Scope.Application.DTOs;

// mode: "first_n" (N = first N pending by time) | "field_equals" (Key, Value) | "all"
public record AcceptRule(string Mode, int? N, string? Key, string? Value);

/// Public registration form, decoupled from HTTP: scalar values plus uploaded files.
public class RegisterSubmission
{
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<SubmissionFile> Files { get; init; } = new List<SubmissionFile>();
}

public record SubmissionFile(string Key, string FileName, long Length, Func<Stream> Open);

public record QuizSummaryDto(int ExitCount, int Score, bool Finished);

public class RegistrationRowDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime CreatedAt { get; init; }
    public int? PackageId { get; init; }
    public string? PaymentMethod { get; init; }
    public bool EmailSent { get; init; }
    public string? EmailError { get; init; }
    public Dictionary<string, string>? Data { get; init; }
    public QuizSummaryDto? Quiz { get; init; }
}

public class AcceptResultDto
{
    public int Id { get; init; }
    public string Status { get; init; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? EmailSent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EmailError { get; init; }
}

public record AcceptedCountDto(int Accepted);
public record StoredFileDto(string Path, string ContentType, string DownloadName);
public record FileContentDto(byte[] Content, string DownloadName);
