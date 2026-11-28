using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Email;

public class SmtpEmailSender(IConfiguration cfg) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        using var client = new SmtpClient(cfg["Smtp:Host"], int.Parse(cfg["Smtp:Port"] ?? "587"))
        {
            EnableSsl = !string.Equals(cfg["Smtp:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase), Timeout = 15000,
            Credentials = new NetworkCredential(cfg["Smtp:User"], cfg["Smtp:Password"]),
        };
        using var msg = new MailMessage(cfg["Smtp:From"] ?? cfg["Smtp:User"]!, to, subject.Replace("\r", " ").Replace("\n", " "), htmlBody) { IsBodyHtml = true };
        await client.SendMailAsync(msg);
    }
}
