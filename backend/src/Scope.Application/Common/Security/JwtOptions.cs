namespace Scope.Application.Common.Security;

public class JwtOptions
{
    public const string Section = "Jwt";
    public const int MinKeyLength = 32;

    /// Signing secret. Deliberately has no default: it must be supplied by configuration or the app will not start.
    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "scope";
    public int ExpiryMinutes { get; set; } = 480;
}
