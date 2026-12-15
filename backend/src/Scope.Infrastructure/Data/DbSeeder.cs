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
        var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        var dir = string.IsNullOrEmpty(dataSource) ? null : Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (dir is not null) Directory.CreateDirectory(dir);
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        // Idempotent schema patch for databases created before ResultsPublished existed.
        try { db.Database.ExecuteSqlRaw("ALTER TABLE Quizzes ADD COLUMN ResultsPublished INTEGER NOT NULL DEFAULT 0"); }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
        foreach (var ddl in new[] { "ALTER TABLE Events ADD COLUMN StartsAt TEXT NULL", "ALTER TABLE Events ADD COLUMN Place TEXT NULL", "ALTER TABLE Registrations ADD COLUMN ReminderSentAt TEXT NULL" })
        {
            try { db.Database.ExecuteSqlRaw(ddl); } catch (Microsoft.Data.Sqlite.SqliteException) { }
        }
        try { db.Database.ExecuteSqlRaw("ALTER TABLE Questions ADD COLUMN ImageUrl TEXT NULL"); }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
        // Payment step (InstaPay / mobile wallet) and quiz "left mid-way" tracking.
        foreach (var ddl in new[]
        {
            "ALTER TABLE Events ADD COLUMN PaymentEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Events ADD COLUMN InstaPayEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Events ADD COLUMN WalletEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Events ADD COLUMN InstaPayHandle TEXT NULL",
            "ALTER TABLE Events ADD COLUMN WalletNumber TEXT NULL",
            "ALTER TABLE Events ADD COLUMN PaymentInstructions TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentStatus INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Registrations ADD COLUMN PaymentReference TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentProofPath TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentTokenHash TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentSubmittedAt TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentConfirmedAt TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN PaymentNote TEXT NULL",
            "ALTER TABLE Attempts ADD COLUMN LeftAt TEXT NULL",
            "ALTER TABLE Events ADD COLUMN PaymentMethodsJson TEXT NULL",
            "ALTER TABLE Events ADD COLUMN TicketEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Events ADD COLUMN TicketTagline TEXT NULL",
            "ALTER TABLE Events ADD COLUMN TicketPostText TEXT NULL",
            "ALTER TABLE Events ADD COLUMN TicketSponsorPath TEXT NULL",
            "CREATE INDEX IF NOT EXISTS IX_Registrations_PaymentTokenHash ON Registrations (PaymentTokenHash)",
        })
        {
            try { db.Database.ExecuteSqlRaw(ddl); } catch (Microsoft.Data.Sqlite.SqliteException) { }
        }
        foreach (var ddl in new[]
        {
            "CREATE TABLE IF NOT EXISTS Settings (Key TEXT NOT NULL CONSTRAINT PK_Settings PRIMARY KEY, Value TEXT NOT NULL)",
            "ALTER TABLE Registrations ADD COLUMN TicketType TEXT NULL",
            "ALTER TABLE Registrations ADD COLUMN Meal INTEGER NULL",
            "CREATE TABLE IF NOT EXISTS ScanLogs (Id INTEGER NOT NULL CONSTRAINT PK_ScanLogs PRIMARY KEY AUTOINCREMENT, Code TEXT NOT NULL, RegistrationId INTEGER NULL, ScannerUserId INTEGER NULL, ScannerName TEXT NOT NULL, ScannedAt TEXT NOT NULL, Result TEXT NOT NULL)",
            "CREATE INDEX IF NOT EXISTS IX_ScanLogs_Code ON ScanLogs (Code)",
            "CREATE INDEX IF NOT EXISTS IX_ScanLogs_RegistrationId ON ScanLogs (RegistrationId)",
            "ALTER TABLE ScanLogs ADD COLUMN EventId INTEGER NULL",
            "ALTER TABLE Quizzes ADD COLUMN PublicCode TEXT NULL",
            "ALTER TABLE Quizzes ADD COLUMN RequiresEmail INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE Attempts ADD COLUMN Token TEXT NULL",
            "ALTER TABLE Attempts ADD COLUMN Email TEXT NULL",
            "ALTER TABLE Attempts ADD COLUMN Name TEXT NULL",
            "ALTER TABLE Attempts ADD COLUMN LastSeenAt TEXT NULL",
            "CREATE TABLE IF NOT EXISTS QuizEntryLogs (Id INTEGER NOT NULL CONSTRAINT PK_QuizEntryLogs PRIMARY KEY AUTOINCREMENT, QuizId INTEGER NOT NULL, Email TEXT NOT NULL, Outcome TEXT NOT NULL, Detail TEXT NULL, AttemptId INTEGER NULL, At TEXT NOT NULL)",
            "CREATE INDEX IF NOT EXISTS IX_QuizEntryLogs_QuizId ON QuizEntryLogs (QuizId)",
            "CREATE INDEX IF NOT EXISTS IX_Attempts_Token ON Attempts (Token)",
            // Lunch counter: the same scan log now records gate scans and meal scans separately.
            "ALTER TABLE ScanLogs ADD COLUMN Mode TEXT NOT NULL DEFAULT 'Gate'",
            "ALTER TABLE ScanLogs ADD COLUMN Overridden INTEGER NOT NULL DEFAULT 0",
            "CREATE INDEX IF NOT EXISTS IX_ScanLogs_Mode ON ScanLogs (Mode)",
            // One meal per ticket, even when two phones scan the same ticket at the same moment.
            "CREATE UNIQUE INDEX IF NOT EXISTS UX_ScanLogs_MealOnce ON ScanLogs (RegistrationId) WHERE Mode = 'Meal' AND Result = 'Ok'",
        })
        {
            try { db.Database.ExecuteSqlRaw(ddl); } catch (Microsoft.Data.Sqlite.SqliteException) { }
        }
        var adminEmail = cfg["Admin:Email"]; var adminPassword = cfg["Admin:Password"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword) && !db.Users.Any(u => u.Role == Role.Admin))
        {
            if (!PasswordPolicy.IsValid(adminPassword, out var why)) throw new InvalidOperationException("Admin:Password " + why);
            db.Users.Add(new AppUser { Name = "Admin", Email = adminEmail.ToLowerInvariant(), Role = Role.Admin, PasswordHash = PasswordHasher.Hash(adminPassword) });
            db.SaveChanges();
        }
        else if (cfg.GetValue<bool>("Admin:Reset") && !string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            // One-off, config-driven admin password reset; switch Admin:Reset off afterwards.
            if (!PasswordPolicy.IsValid(adminPassword, out var why)) throw new InvalidOperationException("Admin:Password " + why);
            var adminLower = adminEmail.ToLowerInvariant();
            var admin = db.Users.FirstOrDefault(u => u.Role == Role.Admin && u.Email == adminLower);
            if (admin is not null) { admin.PasswordHash = PasswordHasher.Hash(adminPassword); db.SaveChanges(); }
        }
    }
}
