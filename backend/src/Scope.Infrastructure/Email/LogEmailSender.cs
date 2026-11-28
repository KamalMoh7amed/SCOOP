using Microsoft.Extensions.Logging;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Email;

/// Used when SMTP is not configured: logs the send and keeps a small in-memory outbox (inspected by tests).
public class LogEmailSender(ILogger<LogEmailSender> log) : IEmailSender
{
    const int OutboxCapacity = 200;
    public static readonly List<(string To, string Subject, string Body)> Outbox = [];

    public Task SendAsync(string to, string subject, string htmlBody)
    {
        lock (Outbox)
        {
            Outbox.Add((to, subject, htmlBody));
            if (Outbox.Count > OutboxCapacity) Outbox.RemoveAt(0); // bounded: bodies contain one-time links
        }
        log.LogInformation("EMAIL to {To}: {Subject}", to, subject);
        return Task.CompletedTask;
    }
}
