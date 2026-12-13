namespace Scope.Domain.Entities;

public class Event
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public bool IsOpen { get; set; } = true;
    public DateTime? RegistrationDeadline { get; set; }
    public int? Capacity { get; set; }
    public DateTime? StartsAt { get; set; } // UTC; a reminder email goes out 24h before
    public string? Place { get; set; }
    public string AcceptanceSubject { get; set; } = "You are accepted";
    public string AcceptanceBody { get; set; } = "Congratulations, you were accepted.";
    // Payment: the admin sets the receiving InstaPay/wallet details per event.
    public bool PaymentEnabled { get; set; }
    public bool InstaPayEnabled { get; set; }
    public bool WalletEnabled { get; set; }
    public string? InstaPayHandle { get; set; }
    public string? WalletNumber { get; set; }
    public string? PaymentInstructions { get; set; }
    public string? PaymentMethodsJson { get; set; } // [{key,label,enabled}]: how attendees say they will pay; no money moves through the site
    // Ticket card: attendee photo + name + event details, and a post text the admin writes for LinkedIn.
    public bool TicketEnabled { get; set; }
    public string? TicketTagline { get; set; }
    public string? TicketPostText { get; set; }
    public string? TicketSponsorPath { get; set; }
    public List<FormField> Fields { get; set; } = new();
    public List<Package> Packages { get; set; } = new();
    public List<Quiz> Quizzes { get; set; } = new();
}
