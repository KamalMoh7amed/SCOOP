using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.Services;

namespace Scope.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration cfg)
    {
        services.AddOptions<JwtOptions>().Bind(cfg.GetSection(JwtOptions.Section))
            .Validate(o => o.Key.Length >= JwtOptions.MinKeyLength, $"Jwt:Key must be set to a random secret of at least {JwtOptions.MinKeyLength} characters.")
            .ValidateOnStart();
        services.Configure<AppOptions>(cfg.GetSection(AppOptions.Section));
        services.AddSingleton<TokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<EventService>();
        services.AddScoped<QuizService>();
        services.AddScoped<PublicQuizService>();
        services.AddScoped<RegistrationService>();
        return services;
    }
}
