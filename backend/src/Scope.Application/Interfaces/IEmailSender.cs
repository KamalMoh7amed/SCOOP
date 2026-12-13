namespace Scope.Application.Interfaces;

/// <summary>An image that travels inside the email and is referenced from the HTML by cid.</summary>
public record InlineImage(string ContentId, string FileName, byte[] Data, string MimeType = "image/png");

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody);

    /// <summary>Sends with images referenced from the body as <c>&lt;img src="cid:ContentId"&gt;</c>.</summary>
    Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<InlineImage>? inlines) =>
        SendAsync(to, subject, htmlBody);
}
