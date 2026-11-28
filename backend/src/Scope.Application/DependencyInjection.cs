using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scope.Application.Common.Security;
using Scope.Application.Services;

namespace Scope.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration cfg)
    {
        services.Configure<JwtOptions>(cfg.GetSection("Jwt"));
        services.AddSingleton<TokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<EventService>();
        services.AddScoped<QuizService>();
        services.AddScoped<RegistrationService>();
        return services;
    }
}
