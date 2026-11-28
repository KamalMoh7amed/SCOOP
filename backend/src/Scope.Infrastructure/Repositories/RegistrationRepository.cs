using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class RegistrationRepository(ScopeDb db) : IRegistrationRepository
{
    public Task<bool> ExistsAsync(int eventId, string email) =>
        db.Registrations.AnyAsync(r => r.EventId == eventId && r.Email == email);

    public Task<int> CountByEventAsync(int eventId) => db.Registrations.CountAsync(r => r.EventId == eventId);

    public Task<Registration?> FindAsync(int id) => db.Registrations.FindAsync(id).AsTask();

    public Task<Registration?> FindWithEventAsync(int id) =>
        db.Registrations.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id);

    public Task<Registration?> FindReadOnlyAsync(int id) =>
        db.Registrations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);

    public Task<Registration?> FindAcceptedAsync(int eventId, int userId) =>
        db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.UserId == userId && r.Status == RegistrationStatus.Accepted);

    public async Task<List<Registration>> ListByEventAsync(int eventId, RegistrationStatus? status)
    {
        var q = db.Registrations.AsNoTracking().Where(r => r.EventId == eventId);
        if (status is not null) q = q.Where(r => r.Status == status);
        return await q.OrderBy(r => r.CreatedAt).ToListAsync();
    }

    public Task<List<Registration>> ListPendingAsync(int eventId) =>
        db.Registrations.Include(r => r.Event)
            .Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Pending)
            .OrderBy(r => r.CreatedAt).ToListAsync();

    public async Task<List<(int EventId, string Name, string? LogoUrl, bool HasQuiz)>> ListAcceptedByUserAsync(int userId)
    {
        var rows = await db.Registrations.AsNoTracking()
            .Where(r => r.UserId == userId && r.Status == RegistrationStatus.Accepted)
            .Select(r => new { r.EventId, Name = r.Event!.Name, r.Event.LogoUrl, HasQuiz = db.Quizzes.Any(q => q.EventId == r.EventId) })
            .ToListAsync();
        return rows.Select(x => (x.EventId, x.Name, x.LogoUrl, x.HasQuiz)).ToList();
    }

    public void Add(Registration registration) => db.Registrations.Add(registration);
    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
