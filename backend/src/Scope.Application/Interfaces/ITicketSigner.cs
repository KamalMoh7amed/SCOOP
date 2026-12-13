namespace Scope.Application.Interfaces;

/// Signs and checks ticket codes so a printed or forwarded QR cannot be made up.
public interface ITicketSigner
{
    /// The text that goes inside the QR: the ticket code plus its signature.
    string Payload(string code);

    /// Reads a scanned payload; false when the signature does not match the code.
    bool TryRead(string payload, out string code);
}
