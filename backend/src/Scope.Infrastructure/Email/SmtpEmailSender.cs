using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Email;

public class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = o.EnableSsl,
            Timeout = 15000,
            Credentials = new NetworkCredential(o.User, o.Password),
        };
        var safeSubject = subject.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        using var msg = new MailMessage(o.From ?? o.User!, to, safeSubject, htmlBody) { IsBodyHtml = true };
        await client.SendMailAsync(msg);
    }
}
