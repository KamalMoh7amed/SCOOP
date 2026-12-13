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
    public string? InfoDate { get; init; }
    public string? InfoPlace { get; init; }
    public string? InfoMessage { get; init; }
    public string? TicketCode { get; init; }
    public string PaymentStatus { get; init; } = "";
    public decimal PaymentAmount { get; init; }
    public string? PaymentReference { get; init; }
    public bool HasPaymentProof { get; init; }
    public string? PaymentNote { get; init; }
    public DateTime? PaymentConfirmedAt { get; init; }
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

public record MyRegistrationDto(string Status, int? PackageId, string? PaymentMethod, string PaymentStatus, string? PaymentReference,
    bool HasPaymentProof, decimal PaymentAmount, Dictionary<string, string> Data);
public record PaymentStateDto(string State, string? Note);
public record SendAllResultDto(int Total, int Sent, int Failed);

/// What a registrant sees on their payment link: where to send the money and how far their payment got.
public class PaymentViewDto
{
    public string EventName { get; init; } = "";
    public string Name { get; init; } = "";
    public string PackageName { get; init; } = "";
    public string PackageDescription { get; init; } = "";
    public decimal Amount { get; init; }
    public string Status { get; init; } = "";
    public string? Method { get; init; }
    public string? Reference { get; init; }
    public string? Note { get; init; }
    public bool HasProof { get; init; }
    public bool InstaPayEnabled { get; init; }
    public bool WalletEnabled { get; init; }
    public string? InstaPayHandle { get; init; }
    public string? WalletNumber { get; init; }
    public string? Instructions { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public DateTime? ConfirmedAt { get; init; }
}

/// Payment fields a registrant (or an admin on their behalf) sends with a registration or on the payment link.
public class PaymentSubmission
{
    public string? Method { get; init; }
    public string? Reference { get; init; }
    public SubmissionFile? Proof { get; init; }
}
public record PaymentNoteDto(string? Note);
public record PaymentLinkDto(int Id, string Token);
public record RegisterResultDto(string Message, string PaymentToken, string PaymentStatus, decimal PaymentAmount, string? TicketCode = null);
public record AcceptedCountDto(int Accepted);
public record StoredFileDto(string Path, string ContentType, string DownloadName);
public record FileContentDto(byte[] Content, string DownloadName);
