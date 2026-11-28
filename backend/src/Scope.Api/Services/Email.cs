using System.Net;
using System.Net.Mail;

namespace Scope.Api.Services;

public interface IEmailSender { Task SendAsync(string to, string subject, string htmlBody); }

public class LogEmailSender(ILogger<LogEmailSender> log) : IEmailSender
{
    public static readonly List<(string To, string Subject, string Body)> Outbox = new();
    public Task SendAsync(string to, string subject, string htmlBody)
    {
        lock (Outbox) Outbox.Add((to, subject, htmlBody));
        log.LogInformation("EMAIL to {To}: {Subject}", to, subject);
        return Task.CompletedTask;
    }
}

public class SmtpEmailSender(IConfiguration cfg) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        using var client = new SmtpClient(cfg["Smtp:Host"], int.Parse(cfg["Smtp:Port"] ?? "587"))
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(cfg["Smtp:User"], cfg["Smtp:Password"]),
        };
        using var msg = new MailMessage(cfg["Smtp:From"] ?? cfg["Smtp:User"]!, to, subject, htmlBody) { IsBodyHtml = true };
        await client.SendMailAsync(msg);
    }
}
