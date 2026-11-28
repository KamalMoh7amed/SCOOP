using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scope.Infrastructure;
using Scope.Infrastructure.Data;
using Scope.Domain.Entities;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var jwt = cfg.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();

// Fail fast on unsafe production config: no default secrets in a real deployment.
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    if (jwt.Key == new JwtOptions().Key || jwt.Key.Length < 32)
        throw new InvalidOperationException("Set Jwt:Key to a random secret of at least 32 characters.");
}

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 30_000_000);
builder.Services.AddInfrastructure(cfg, builder.Environment);
builder.Services.Configure<JwtOptions>(cfg.GetSection("Jwt"));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer, ValidAudience = jwt.Issuer,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ClockSkew = TimeSpan.FromSeconds(10),
    };
});
builder.Services.AddAuthorization();

static RateLimitPartition<string> PerIp(HttpContext c, int limit, TimeSpan window) =>
    RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "x",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window });
var testing = builder.Environment.IsEnvironment("Testing");
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", c => PerIp(c, testing ? 10_000 : 20, TimeSpan.FromMinutes(1)));
    o.AddPolicy("register", c => PerIp(c, testing ? 10_000 : 30, TimeSpan.FromMinutes(10)));
    o.AddPolicy("quiz", c => PerIp(c, testing ? 10_000 : 600, TimeSpan.FromMinutes(1)));
});
builder.Services.AddControllers();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins((cfg["Cors:Origins"] ?? "http://localhost:5173").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .WithHeaders("Authorization", "Content-Type").WithMethods("GET", "POST", "PUT", "DELETE")));

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    DbSeeder.Seed(scope.ServiceProvider, cfg);
}

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    h["Cache-Control"] = "no-store";
    await next();
});
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program { }
