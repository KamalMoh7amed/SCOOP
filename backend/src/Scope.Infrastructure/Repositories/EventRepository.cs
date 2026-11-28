using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class EventRepository(ScopeDb db) : IEventRepository
{
    public Task<List<Event>> ListOpenAsync() =>
        db.Events.AsNoTracking().Include(e => e.Fields).Include(e => e.Packages)
            .Where(e => e.IsOpen && (e.RegistrationDeadline == null || e.RegistrationDeadline > DateTime.UtcNow))
            .OrderByDescending(e => e.Id).ToListAsync();

    public Task<Event?> FindAsync(int id) =>
        db.Events.Include(x => x.Fields).Include(x => x.Packages).FirstOrDefaultAsync(x => x.Id == id);

    public Task<Event?> FindReadOnlyAsync(int id) =>
        db.Events.AsNoTracking().Include(x => x.Fields).Include(x => x.Packages).FirstOrDefaultAsync(x => x.Id == id);

    public Task<bool> ExistsAsync(int id) => db.Events.AnyAsync(e => e.Id == id);

    public async Task<List<(Event Event, int Registrations)>> ListAdminWithCountsAsync()
    {
        var rows = await db.Events.AsNoTracking().OrderByDescending(e => e.Id)
            .Select(e => new { Event = e, Count = db.Registrations.Count(r => r.EventId == e.Id) }).ToListAsync();
        return rows.Select(x => (x.Event, x.Count)).ToList();
    }

    public void Add(Event e) => db.Events.Add(e);
    public void Remove(Event e) => db.Events.Remove(e);
    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
