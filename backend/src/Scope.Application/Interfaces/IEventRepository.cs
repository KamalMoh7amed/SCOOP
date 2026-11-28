using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IEventRepository
{
    Task<List<Event>> ListOpenAsync();
    Task<Event?> FindAsync(int id);           // tracked, with fields and packages
    Task<Event?> FindReadOnlyAsync(int id);   // detached, with fields and packages
    Task<bool> ExistsAsync(int id);
    Task<List<(Event Event, int Registrations)>> ListAdminWithCountsAsync();
    void Add(Event e);
    void Remove(Event e);
    Task SaveChangesAsync();
}
