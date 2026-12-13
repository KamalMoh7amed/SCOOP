using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Tickets;

/// Stand-in where System.Drawing is unavailable (anything that is not Windows).
public sealed class NullTicketRenderer : ITicketRenderer
{
    public byte[] RenderTicket(string name, string ticketCode, string qrPayload) =>
        throw new PlatformNotSupportedException("Ticket images are drawn with System.Drawing and need Windows.");
}
