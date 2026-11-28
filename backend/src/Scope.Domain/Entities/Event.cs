namespace Scope.Domain.Entities;

public class Event
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public bool IsOpen { get; set; } = true;
    public DateTime? RegistrationDeadline { get; set; }
    public int? Capacity { get; set; }
    public string AcceptanceSubject { get; set; } = "You are accepted";
    public string AcceptanceBody { get; set; } = "Congratulations, you were accepted.";
    public List<FormField> Fields { get; set; } = new();
    public List<Package> Packages { get; set; } = new();
    public Quiz? Quiz { get; set; }
}
