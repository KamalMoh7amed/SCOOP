namespace Scope.Application.Common.Security;

public static class PasswordPolicy
{
    public static bool IsValid(string? p, out string reason)
    {
        reason = "";
        if (p is null || p.Length < 8) reason = "must be at least 8 characters";
        else if (p.Length > 128) reason = "is too long";
        else if (!p.Any(char.IsLetter) || !p.Any(char.IsDigit)) reason = "must contain a letter and a digit";
        return reason == "";
    }
}
