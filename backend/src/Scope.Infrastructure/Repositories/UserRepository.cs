using Microsoft.EntityFrameworkCore;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Repositories;

public class UserRepository(ScopeDb db) : IUserRepository
{
    public Task<AppUser?> FindByEmailAsync(string email) => db.Users.FirstOrDefaultAsync(u => u.Email == email);
    public Task<AppUser?> FindByIdAsync(int id) => db.Users.FirstOrDefaultAsync(u => u.Id == id);
    public Task<AppUser?> FindBySetupTokenAsync(string tokenHash) => db.Users.FirstOrDefaultAsync(u => u.SetupToken == tokenHash);
    public async Task AddAsync(AppUser user) => await db.Users.AddAsync(user);
    public async Task SaveChangesAsync() => await db.SaveChangesAsync();
}
