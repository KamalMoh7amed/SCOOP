namespace Scope.Domain.Entities;

/// One scan at the gate or at the lunch counter: who scanned, when, which ticket, and what the result was.
public class ScanLog
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public int? RegistrationId { get; set; }
    /// Which event this scan was made for (the gate's selected event), so totals can be counted per event.
    public int? EventId { get; set; }
    public int? ScannerUserId { get; set; }
    public string ScannerName { get; set; } = "";
    public DateTime ScannedAt { get; set; }
    /// Ok, Duplicate, Forged, NotFound, NotAccepted, WrongEvent, NoMeal, Override
    public string Result { get; set; } = "";
    /// Gate (entry) or Meal (lunch counter). Older rows are gate scans.
    public string Mode { get; set; } = "Gate";
    /// True on the row an admin added to hand a meal to a ticket that had already taken one.
    public bool Overridden { get; set; }
}
