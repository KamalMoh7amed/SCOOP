namespace Scope.Application.Interfaces;

/// <summary>
/// Draws the attendee's ticket: the event artwork with the attendee name, the ticket number and the
/// QR printed on it. Returns a PNG.
/// </summary>
public interface ITicketRenderer
{
    byte[] RenderTicket(string name, string ticketCode, string qrPayload);
}
