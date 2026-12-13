namespace Scope.Application.DTOs;

public record FieldDto(string Key, string Label, string Type, string? Options, bool Required, int Order);
public record PackageDto(string Name, string? Description, decimal Price, int? Id = null);
public record EventDto(string Name, string? Description, string? LogoUrl, bool IsOpen,
    string? AcceptanceSubject, string? AcceptanceBody, List<FieldDto>? Fields, List<PackageDto>? Packages,
    DateTime? RegistrationDeadline = null, int? Capacity = null, DateTime? StartsAt = null, string? Place = null,
    bool PaymentEnabled = false, string? InstaPayHandle = null, string? WalletNumber = null, string? PaymentInstructions = null,
    bool InstaPayEnabled = false, bool WalletEnabled = false,
    bool TicketEnabled = false, string? TicketTagline = null, string? TicketPostText = null, bool TicketSponsor = false, List<PayMethodDto>? PaymentMethods = null);
public record PayMethodDto(string Key, string Label, bool Enabled);

public record PublicFieldDto(string Key, string Label, string Type, string? Options, bool Required);
public record PublicPackageDto(int Id, string Name, string? Description, decimal Price);

public class PublicEventDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public string? LogoUrl { get; init; }
    public bool IsOpen { get; init; }
    public DateTime? RegistrationDeadline { get; init; }
    public int? Capacity { get; init; }
    public List<PublicFieldDto> Fields { get; init; } = new();
    public List<PublicPackageDto> Packages { get; init; } = new();
    public bool PaymentEnabled { get; init; }
    public bool TicketEnabled { get; init; }
    public List<string> PaymentMethods { get; init; } = new();
}

public record AdminEventDto(int Id, string Name, string? LogoUrl, bool IsOpen, int Registrations);
public record IdDto(int Id);
