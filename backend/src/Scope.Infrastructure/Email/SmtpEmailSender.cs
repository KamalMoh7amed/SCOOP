using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Microsoft.Extensions.Options;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Email;

public class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody) => SendAsync(to, subject, htmlBody, null);

    public async Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<InlineImage>? inlines)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = o.EnableSsl,
            Timeout = 20000,
            Credentials = new NetworkCredential(o.User, o.Password),
        };
        var safeSubject = subject.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        using var msg = new MailMessage { From = new MailAddress(o.From ?? o.User!), Subject = safeSubject, IsBodyHtml = true };
        msg.To.Add(to);

        var view = AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, "text/html");
        var keep = new List<LinkedResource>();
        foreach (var img in inlines ?? [])
        {
            var res = new LinkedResource(new MemoryStream(img.Data), new ContentType(img.MimeType))
            {
                ContentId = img.ContentId,
                TransferEncoding = TransferEncoding.Base64,
            };
            res.ContentType.Name = img.FileName;
            view.LinkedResources.Add(res);
            keep.Add(res);
        }
        msg.AlternateViews.Add(view);
        try { await client.SendMailAsync(msg); }
        finally { foreach (var r in keep) r.Dispose(); }
    }
}
