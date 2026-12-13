namespace Scope.Domain.Entities;

/// One scan at the gate: who scanned, when, which ticket, and what the result was.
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
    /// Ok, Duplicate, Forged, NotFound, NotAccepted
    public string Result { get; set; } = "";
}
