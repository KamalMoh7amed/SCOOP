using Scope.Domain.Entities;

namespace Scope.Application.Interfaces;

public interface IUserRepository
{
    Task<AppUser?> FindByEmailAsync(string email);
    Task<AppUser?> FindByIdAsync(int id);
    Task<AppUser?> FindBySetupTokenAsync(string tokenHash);
    Task AddAsync(AppUser user);
    Task SaveChangesAsync();
}
