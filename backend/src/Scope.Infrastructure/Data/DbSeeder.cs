using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scope.Application.Common.Security;
using Scope.Domain.Entities;

namespace Scope.Infrastructure.Data;

public static class DbSeeder
{
    public static void Seed(IServiceProvider services, IConfiguration cfg)
    {
        var db = services.GetRequiredService<ScopeDb>();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        var adminEmail = cfg["Admin:Email"]; var adminPassword = cfg["Admin:Password"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword) && !db.Users.Any(u => u.Role == Role.Admin))
        {
            if (!PasswordPolicy.IsValid(adminPassword, out var why)) throw new InvalidOperationException("Admin:Password " + why);
            db.Users.Add(new AppUser { Email = adminEmail.ToLowerInvariant(), Role = Role.Admin, PasswordHash = PasswordHasher.Hash(adminPassword) });
            db.SaveChanges();
        }
    }
}
