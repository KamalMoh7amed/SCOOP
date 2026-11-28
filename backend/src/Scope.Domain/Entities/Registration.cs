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
}
