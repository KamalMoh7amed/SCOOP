using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scope.Api.Middleware;
using Scope.Application;
using Scope.Application.Common.Security;
using Scope.Infrastructure;
using Scope.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var jwt = cfg.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
// Fail fast: there is no default signing secret, in any environment.
if (jwt.Key.Length < JwtOptions.MinKeyLength)
    throw new InvalidOperationException($"Set Jwt:Key to a random secret of at least {JwtOptions.MinKeyLength} characters.");

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 30_000_000);
builder.Services.AddApplication(cfg);
builder.Services.AddInfrastructure(cfg, builder.Environment);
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
    RateLimitPartition.GetFixedWindowLimiter("ip:" + (c.Connection.RemoteIpAddress?.ToString() ?? "x"),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window });
// Logged-in attendees are limited per account, not per IP: a whole hall shares one Wi-Fi address.
static RateLimitPartition<string> PerUser(HttpContext c, int userLimit, int ipLimit, TimeSpan window)
{
    var uid = c.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    return uid is null ? PerIp(c, ipLimit, window)
        : RateLimitPartition.GetFixedWindowLimiter("u:" + uid, _ => new FixedWindowRateLimiterOptions { PermitLimit = userLimit, Window = window });
}
var testing = builder.Environment.IsEnvironment("Testing");
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    // Password guessing is stopped per account by the lockout; the IP limit only has to survive a hall on one Wi-Fi.
    o.AddPolicy("auth", c => PerIp(c, testing ? 10_000 : 300, TimeSpan.FromMinutes(1)));
    o.AddPolicy("register", c => PerUser(c, testing ? 10_000 : 20, testing ? 10_000 : 30, TimeSpan.FromMinutes(10)));
    o.AddPolicy("quiz", c => PerUser(c, testing ? 10_000 : 120, testing ? 10_000 : 600, TimeSpan.FromMinutes(1)));
});
builder.Services.AddControllers();
if (!testing) builder.Services.AddHostedService<Scope.Api.ReminderWorker>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins((cfg["Cors:Origins"] ?? "http://localhost:5173").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .WithHeaders("Authorization", "Content-Type").WithMethods("GET", "POST", "PUT", "DELETE")));

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    DbSeeder.Seed(scope.ServiceProvider, cfg);
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseDefaultFiles();
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/uploads"))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=604800";
    },
});
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html");
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).DisableRateLimiting();
app.Run();

public partial class Program { }
