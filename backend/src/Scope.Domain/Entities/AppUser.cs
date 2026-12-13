namespace Scope.Domain.Entities;

public class AppUser
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? PasswordHash { get; set; }
    public Role Role { get; set; } = Role.User;
    public string? SetupToken { get; set; }
    public DateTime? SetupTokenExpiresAt { get; set; }
    public int FailedLogins { get; set; }
    public DateTime? LockedUntil { get; set; }
}
