namespace Scope.Application.Common.Security;

public class JwtOptions
{
    public string Key { get; set; } = "dev-only-change-me-dev-only-change-me-123456";
    public string Issuer { get; set; } = "scope";
    public int ExpiryMinutes { get; set; } = 480;
}
