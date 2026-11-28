using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IRegistrationRepository
{
    Task<bool> ExistsAsync(int eventId, string email);
    Task<int> CountByEventAsync(int eventId);
    Task<Registration?> FindAsync(int id);
    Task<Registration?> FindWithEventAsync(int id);
    Task<Registration?> FindReadOnlyAsync(int id);
    Task<Registration?> FindAcceptedAsync(int eventId, int userId);
    Task<List<Registration>> ListByEventAsync(int eventId, RegistrationStatus? status);
    Task<List<Registration>> ListPendingAsync(int eventId);
    Task<List<(int EventId, string Name, string? LogoUrl, bool HasQuiz)>> ListAcceptedByUserAsync(int userId);
    void Add(Registration registration);
    Task SaveChangesAsync();
}
