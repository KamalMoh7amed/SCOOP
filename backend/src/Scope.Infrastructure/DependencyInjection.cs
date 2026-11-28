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
        services.AddDbContext<ScopeDb>(o => o.UseSqlite(cfg.GetConnectionString("Default") ?? "Data Source=scope.db"));
        services.Configure<SmtpOptions>(cfg.GetSection(SmtpOptions.Section));
        if (!string.IsNullOrWhiteSpace(cfg[$"{SmtpOptions.Section}:Host"]))
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, LogEmailSender>();
        services.AddSingleton<IFileStorage>(new LocalFileStorage(Path.Combine(env.ContentRootPath, "uploads")));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IRegistrationRepository, RegistrationRepository>();
        services.AddScoped<IQuizRepository, QuizRepository>();
        return services;
    }
}
