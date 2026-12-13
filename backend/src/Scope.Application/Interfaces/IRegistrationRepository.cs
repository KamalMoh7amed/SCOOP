using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IRegistrationRepository
{
    Task<bool> ExistsAsync(int eventId, string email);
    Task<bool> TicketCodeExistsAsync(string code);
    Task<int> CountByEventAsync(int eventId);
    Task<Registration?> FindAsync(int id);
    Task<Registration?> FindWithEventAsync(int id);
    Task<Registration?> FindReadOnlyAsync(int id);
    Task<Registration?> FindAcceptedAsync(int eventId, int userId);
    Task<Registration?> FindAcceptedByEmailAsync(int eventId, string email);
    Task<List<Registration>> ListByEventAsync(int eventId, RegistrationStatus? status);
    Task<List<Registration>> ListAcceptedTrackedAsync(int eventId); // tracked, with event
    Task<List<Registration>> ListDueRemindersAsync(DateTime now); // accepted, not reminded, event starts within 24h
    Task<List<Registration>> ListPendingAsync(int eventId);
    Task<Registration?> FindByUserAsync(int eventId, int userId);   // tracked
    Task<Registration?> FindByPaymentTokenAsync(string tokenHash);  // tracked, with event and packages
    Task<List<Registration>> ListByUserAsync(int userId);          // detached, with event
    void Add(Registration registration);
    Task SaveChangesAsync();
}
