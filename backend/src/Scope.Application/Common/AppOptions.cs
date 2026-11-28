namespace Scope.Application.Common;

/// Application-level settings bound from the "App" configuration section.
public class AppOptions
{
    public const string Section = "App";
    public string FrontendUrl { get; set; } = "http://localhost:5173";
}
