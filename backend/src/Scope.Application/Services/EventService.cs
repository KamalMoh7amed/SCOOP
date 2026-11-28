using System.Text.RegularExpressions;
using Scope.Application.Common;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;

namespace Scope.Application.Services;

public class EventService(IEventRepository events)
{
    public async Task<List<PublicEventDto>> ListOpen() =>
        (await events.ListOpenAsync()).Select(ToPublic).ToList();

    public async Task<ServiceResult<PublicEventDto>> Get(int id)
    {
        var e = await events.FindReadOnlyAsync(id);
        return e is null ? ServiceResult<PublicEventDto>.NotFound() : ServiceResult<PublicEventDto>.Ok(ToPublic(e));
    }

    /// Full editable representation (includes acceptance email text, which the public DTO deliberately omits).
    public async Task<ServiceResult<EventDto>> AdminGet(int id)
    {
        var e = await events.FindReadOnlyAsync(id);
        if (e is null) return ServiceResult<EventDto>.NotFound();
        return ServiceResult<EventDto>.Ok(new EventDto(
            e.Name, e.Description, e.LogoUrl, e.IsOpen, e.AcceptanceSubject, e.AcceptanceBody,
            e.Fields.OrderBy(f => f.Order).Select(f => new FieldDto(f.Key, f.Label, f.Type, f.Options, f.Required, f.Order)).ToList(),
            e.Packages.Select(p => new PackageDto(p.Name, p.Description, p.Price)).ToList(),
            e.RegistrationDeadline, e.Capacity));
    }

    public async Task<List<AdminEventDto>> AdminList() =>
        (await events.ListAdminWithCountsAsync())
        .Select(x => new AdminEventDto(x.Event.Id, x.Event.Name, x.Event.LogoUrl, x.Event.IsOpen, x.Registrations)).ToList();

    public async Task<ServiceResult<IdDto>> Create(EventDto dto)
    {
        if (Validate(dto) is { } bad) return ServiceResult<IdDto>.BadRequest(bad);
        var e = new Event();
        Apply(e, dto);
        events.Add(e);
        await events.SaveChangesAsync();
        return ServiceResult<IdDto>.Ok(new IdDto(e.Id));
    }

    public async Task<ServiceResult<IdDto>> Update(int id, EventDto dto)
    {
        var e = await events.FindAsync(id);
        if (e is null) return ServiceResult<IdDto>.NotFound();
        if (Validate(dto) is { } bad) return ServiceResult<IdDto>.BadRequest(bad);
        Apply(e, dto);
        await events.SaveChangesAsync();
        return ServiceResult<IdDto>.Ok(new IdDto(e.Id));
    }

    public async Task<ServiceResult> Delete(int id)
    {
        var e = await events.FindAsync(id);
        if (e is null) return ServiceResult.NotFound();
        events.Remove(e);
        await events.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    static PublicEventDto ToPublic(Event e) => new()
    {
        Id = e.Id, Name = e.Name, Description = e.Description, LogoUrl = e.LogoUrl, IsOpen = e.IsOpen,
        RegistrationDeadline = e.RegistrationDeadline, Capacity = e.Capacity,
        Fields = e.Fields.OrderBy(f => f.Order).Select(f => new PublicFieldDto(f.Key, f.Label, f.Type, f.Options, f.Required)).ToList(),
        Packages = e.Packages.Select(p => new PublicPackageDto(p.Id, p.Name, p.Description, p.Price)).ToList(),
    };

    static string? Validate(EventDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Length > 150) return "Name is required (max 150 characters)";
        if (d.Description?.Length > 4000) return "Description is too long";
        if (!string.IsNullOrWhiteSpace(d.LogoUrl) && !(Uri.TryCreate(d.LogoUrl, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http")))
            return "Logo must be an http(s) URL";
        if (d.AcceptanceBody?.Length > 5000 || d.AcceptanceSubject?.Length > 200) return "Acceptance message is too long";
        if (d.Capacity is < 1) return "Capacity must be positive";
        var keys = new HashSet<string>();
        foreach (var f in d.Fields ?? new())
        {
            if (string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 120) return "Every field needs a label";
            var k = Regex.Replace(f.Label.ToLowerInvariant(), "[^a-z0-9]+", "_");
            if (!string.IsNullOrEmpty(f.Key)) k = f.Key;
            if (k is "name" or "email" or "packageId" or "paymentMethod") return $"Field key '{k}' is reserved";
            if (!Regex.IsMatch(k, "^[a-zA-Z0-9_]{1,60}$") || !keys.Add(k)) return $"Field '{f.Label}' needs a unique key (letters, digits, underscore)";
            if (f.Type is not ("text" or "email" or "phone" or "number" or "select" or "file" or "image")) return $"Unknown field type '{f.Type}'";
            if (f.Type == "select" && string.IsNullOrWhiteSpace(f.Options)) return $"'{f.Label}' needs options";
        }
        foreach (var p in d.Packages ?? new()) if (string.IsNullOrWhiteSpace(p.Name) || p.Price < 0) return "Packages need a name and a non-negative price";
        return null;
    }

    static void Apply(Event e, EventDto dto)
    {
        e.RegistrationDeadline = dto.RegistrationDeadline;
        e.Capacity = dto.Capacity;
        e.Name = dto.Name.Trim();
        e.Description = dto.Description;
        e.LogoUrl = dto.LogoUrl;
        e.IsOpen = dto.IsOpen;
        if (dto.AcceptanceSubject is not null) e.AcceptanceSubject = dto.AcceptanceSubject;
        if (dto.AcceptanceBody is not null) e.AcceptanceBody = dto.AcceptanceBody;
        if (dto.Fields is not null)
        {
            e.Fields.Clear();
            e.Fields.AddRange(dto.Fields.Select(f => new FormField
            { Key = string.IsNullOrEmpty(f.Key) ? Regex.Replace(f.Label.ToLowerInvariant(), "[^a-z0-9]+", "_") : f.Key, Label = f.Label, Type = f.Type, Options = f.Options, Required = f.Required, Order = f.Order }));
        }
        if (dto.Packages is not null)
        {
            e.Packages.Clear();
            e.Packages.AddRange(dto.Packages.Select(p => new Package { Name = p.Name, Description = p.Description, Price = p.Price }));
        }
    }
}
