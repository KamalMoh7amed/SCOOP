namespace Scope.Domain.Entities;

/// Small key/value store for server-side settings that must not live in code (e.g. the ticket signing key).
public class Setting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
