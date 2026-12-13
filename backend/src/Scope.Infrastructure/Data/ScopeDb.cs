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
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ScanLog> ScanLogs => Set<ScanLog>();
    public DbSet<QuizEntryLog> QuizEntryLogs => Set<QuizEntryLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Setting>().HasKey(s => s.Key);
        modelBuilder.Entity<ScanLog>().HasIndex(s => s.Code);
        modelBuilder.Entity<ScanLog>().HasIndex(s => s.RegistrationId);
        modelBuilder.Entity<AppUser>().HasIndex(u => u.Email).IsUnique();
        modelBuilder.Entity<AppUser>().HasIndex(u => u.SetupToken);
        modelBuilder.Entity<Registration>().HasIndex(r => new { r.EventId, r.Email }).IsUnique();
        modelBuilder.Entity<Registration>().HasIndex(r => new { r.EventId, r.Status });
        modelBuilder.Entity<QuizAttempt>().HasIndex(a => new { a.QuizId, a.UserId }).IsUnique();
        modelBuilder.Entity<Registration>().HasIndex(r => r.PaymentTokenHash);
        modelBuilder.Entity<Quiz>().HasIndex(q => q.EventId);
        modelBuilder.Entity<Event>().HasMany(e => e.Quizzes).WithOne().HasForeignKey(q => q.EventId);
    }
}
