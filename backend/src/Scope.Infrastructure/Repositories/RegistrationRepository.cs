using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class RegistrationRepository(ScopeDb db) : IRegistrationRepository
{
    public Task<bool> ExistsAsync(int eventId, string email) =>
        db.Registrations.AnyAsync(r => r.EventId == eventId && r.Email == email);

    public Task<bool> TicketCodeExistsAsync(string code) =>
        db.Registrations.AnyAsync(r => r.TicketCode == code);

    public Task<int> CountByEventAsync(int eventId) => db.Registrations.CountAsync(r => r.EventId == eventId);

    public Task<Registration?> FindAsync(int id) => db.Registrations.FindAsync(id).AsTask();

    public Task<Registration?> FindWithEventAsync(int id) =>
        db.Registrations.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id);

    public Task<Registration?> FindReadOnlyAsync(int id) =>
        db.Registrations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);

    public Task<Registration?> FindAcceptedAsync(int eventId, int userId) =>
        db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.UserId == userId && r.Status == RegistrationStatus.Accepted);

    public Task<Registration?> FindAcceptedByEmailAsync(int eventId, string email) =>
        db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.Email == email && r.Status == RegistrationStatus.Accepted);

    public async Task<List<Registration>> ListByEventAsync(int eventId, RegistrationStatus? status)
    {
        var q = db.Registrations.AsNoTracking().Where(r => r.EventId == eventId);
        if (status is not null) q = q.Where(r => r.Status == status);
        return await q.OrderBy(r => r.CreatedAt).ToListAsync();
    }

    public Task<List<Registration>> ListAcceptedTrackedAsync(int eventId) =>
        db.Registrations.Include(r => r.Event).Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Accepted).OrderBy(r => r.CreatedAt).ToListAsync();

    public Task<List<Registration>> ListDueRemindersAsync(DateTime now) =>
        db.Registrations.Include(r => r.Event)
            .Where(r => r.Status == RegistrationStatus.Accepted && r.ReminderSentAt == null
                        && r.Event!.StartsAt != null && r.Event.StartsAt > now && r.Event.StartsAt <= now.AddHours(24))
            .ToListAsync();

    public Task<List<Registration>> ListPendingAsync(int eventId) =>
        db.Registrations.Include(r => r.Event)
            .Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Pending)
            .OrderBy(r => r.CreatedAt).ToListAsync();

    public Task<Registration?> FindByUserAsync(int eventId, int userId) =>
        db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.UserId == userId);

    public Task<List<Registration>> ListByUserAsync(int userId) =>
        db.Registrations.AsNoTracking().Include(r => r.Event).ThenInclude(e => e!.Packages)
            .Where(r => r.UserId == userId).OrderByDescending(r => r.CreatedAt).ToListAsync();

    public Task<Registration?> FindByPaymentTokenAsync(string tokenHash) =>
        db.Registrations.Include(r => r.Event).ThenInclude(e => e!.Packages)
            .FirstOrDefaultAsync(r => r.PaymentTokenHash == tokenHash);

    public void Add(Registration registration) => db.Registrations.Add(registration);
    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
