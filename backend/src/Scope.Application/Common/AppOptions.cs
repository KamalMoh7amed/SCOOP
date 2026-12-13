namespace Scope.Application.Common;

/// Application-level settings bound from the "App" configuration section.
public class AppOptions
{
    public const string Section = "App";
    public string FrontendUrl { get; set; } = "http://localhost:5173";
    public string ApiUrl { get; set; } = "";
    /// HMAC key for ticket QR codes. Leave empty to let the server create one and keep it in the database.
    public string? TicketSigningKey { get; set; }
}
