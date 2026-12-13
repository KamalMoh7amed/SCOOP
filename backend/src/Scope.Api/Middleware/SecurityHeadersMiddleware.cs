namespace Scope.Api.Middleware;

/// Adds baseline security headers to every response.
public class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        var isApi = ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/health");
        h["Content-Security-Policy"] = isApi
            ? "default-src 'none'; frame-ancestors 'none'"
            : "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; font-src 'self' data:; connect-src 'self'; frame-ancestors 'none'";
        if (isApi) h["Cache-Control"] = "no-store";
        await next(ctx);
    }
}
