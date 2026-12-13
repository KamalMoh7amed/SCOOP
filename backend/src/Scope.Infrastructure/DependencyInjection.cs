using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scope.Application.Interfaces;
using Scope.Infrastructure.Data;
using Scope.Infrastructure.Email;
using Scope.Infrastructure.Files;
using Scope.Infrastructure.Repositories;

namespace Scope.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg, IHostEnvironment env)
    {
        var csb = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(cfg.GetConnectionString("Default") ?? "Data Source=scope.db");
        // Relative database paths are resolved against the app folder, not the process working directory (IIS differs).
        csb.DataSource = Path.GetFullPath(csb.DataSource, env.ContentRootPath);
        services.AddDbContext<ScopeDb>(o => o.UseSqlite(csb.ToString()));
        services.Configure<SmtpOptions>(cfg.GetSection(SmtpOptions.Section));
        if (!string.IsNullOrWhiteSpace(cfg[$"{SmtpOptions.Section}:Host"]))
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, LogEmailSender>();
        services.AddSingleton<IFileStorage>(new LocalFileStorage(Path.GetFullPath(cfg["Storage:UploadsDir"] ?? Path.Combine(env.ContentRootPath, "uploads"), env.ContentRootPath)));
        if (OperatingSystem.IsWindows())
            services.AddSingleton<ITicketRenderer, Scope.Infrastructure.Tickets.TicketRenderer>();
        else
            services.AddSingleton<ITicketRenderer, Scope.Infrastructure.Tickets.NullTicketRenderer>();
        services.AddScoped<ITicketSigner, Scope.Infrastructure.Security.TicketSigner>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IRegistrationRepository, RegistrationRepository>();
        services.AddScoped<IQuizRepository, QuizRepository>();
        return services;
    }
}
