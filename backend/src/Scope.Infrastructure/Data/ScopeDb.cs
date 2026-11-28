using Microsoft.EntityFrameworkCore;
using Scope.Domain.Entities;

namespace Scope.Infrastructure.Data;

public class ScopeDb(DbContextOptions<ScopeDb> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<FormField> FormFields => Set<FormField>();
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuizAttempt> Attempts => Set<QuizAttempt>();
    public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>().HasIndex(u => u.Email).IsUnique();
        b.Entity<AppUser>().HasIndex(u => u.SetupToken);
        b.Entity<Registration>().HasIndex(r => new { r.EventId, r.Email }).IsUnique();
        b.Entity<Registration>().HasIndex(r => new { r.EventId, r.Status });
        b.Entity<QuizAttempt>().HasIndex(a => new { a.QuizId, a.UserId }).IsUnique();
        b.Entity<Quiz>().HasIndex(q => q.EventId).IsUnique();
        b.Entity<Event>().HasOne(e => e.Quiz).WithOne().HasForeignKey<Quiz>(q => q.EventId);
    }
}
