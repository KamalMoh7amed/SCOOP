using Microsoft.Extensions.Logging;
using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Email;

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
