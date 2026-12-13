using Scope.Application.Services;

namespace Scope.Api;

/// Checks every 15 minutes for events starting within 24 hours and sends each accepted attendee one reminder.
public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<RegistrationService>().SendDueReminders();
                if (n > 0) log.LogInformation("Sent {Count} reminder emails", n);
            }
            catch (Exception ex) { log.LogWarning(ex, "Reminder pass failed"); }
            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }
}
