namespace Scope.Application.DTOs;

public record FieldDto(string Key, string Label, string Type, string? Options, bool Required, int Order);
public record PackageDto(string Name, string? Description, decimal Price);
public record EventDto(string Name, string? Description, string? LogoUrl, bool IsOpen,
    string? AcceptanceSubject, string? AcceptanceBody, List<FieldDto>? Fields, List<PackageDto>? Packages,
    DateTime? RegistrationDeadline = null, int? Capacity = null);
