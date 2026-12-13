namespace Scope.Domain.Entities;

public class Registration
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event? Event { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string DataJson { get; set; } = "{}";
    public int? PackageId { get; set; }
    public string? PaymentMethod { get; set; }
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Pending;
    public int? UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; set; }
    public DateTime? EmailSentAt { get; set; }
    public string? EmailError { get; set; }
    public string? TicketCode { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    /// Admin override of the gate label ("A"/"B"). Empty means: take it from the package.
    public string? TicketType { get; set; }
    /// Admin override of the meal flag. Null means: take it from the package.
    public bool? Meal { get; set; }
    // Details the admin sends to an attendee (shown in their account and in the email).
    public string? InfoDate { get; set; }
    public string? InfoPlace { get; set; }
    public string? InfoMessage { get; set; }
    // Payment tracking. The proof file is stored like any upload; only admins can download it.
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.NotRequired;
    public string? PaymentReference { get; set; }
    public string? PaymentProofPath { get; set; }
    public string? PaymentTokenHash { get; set; } // SHA-256 of the link a registrant uses to send their payment
    public DateTime? PaymentSubmittedAt { get; set; }
    public DateTime? PaymentConfirmedAt { get; set; }
    public string? PaymentNote { get; set; }
}
