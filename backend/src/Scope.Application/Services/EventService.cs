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
            e.Packages.OrderBy(p => p.Id).Select(p => new PackageDto(p.Name, p.Description, p.Price, p.Id)).ToList(),
            e.RegistrationDeadline, e.Capacity, e.StartsAt, e.Place,
            e.PaymentEnabled, e.InstaPayHandle, e.WalletNumber, e.PaymentInstructions, e.InstaPayEnabled, e.WalletEnabled,
            e.TicketEnabled, e.TicketTagline, e.TicketPostText, e.TicketSponsorPath is not null, PayMethods.Read(e)));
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
        PaymentEnabled = e.PaymentEnabled, PaymentMethods = PayMethods.Enabled(e),
        TicketEnabled = e.TicketEnabled,
    };

    static string? Validate(EventDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Length > 150) return "Name is required (max 150 characters)";
        if (d.Description?.Length > 4000) return "Description is too long";
        if (!string.IsNullOrWhiteSpace(d.LogoUrl) && !(Uri.TryCreate(d.LogoUrl, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http")))
            return "Logo must be an http(s) URL";
        if (d.AcceptanceBody?.Length > 5000 || d.AcceptanceSubject?.Length > 200) return "Acceptance message is too long";
        if (d.Capacity is < 1) return "Capacity must be positive";
        if (d.InstaPayHandle?.Length > 120) return "InstaPay handle is too long";
        if (d.WalletNumber?.Length > 40) return "Wallet number is too long";
        if (d.PaymentInstructions?.Length > 1000) return "Payment instructions are too long";
        if (d.TicketPostText?.Length > 1200 || d.TicketTagline?.Length > 150) return "Ticket text is too long";
        if (d.PaymentEnabled && !(d.PaymentMethods ?? new()).Any(m => m.Enabled && !string.IsNullOrWhiteSpace(m.Label)))
            return "Turn on at least one payment method (or switch payment off)";
        if ((d.PaymentMethods?.Count ?? 0) > 10 || (d.PaymentMethods ?? new()).Any(m => m.Label?.Length > 40)) return "Payment method names: up to 10 methods, 40 characters each";
        var keys = new HashSet<string>();
        var fieldIndex = 0;
        foreach (var f in d.Fields ?? new())
        {
            fieldIndex++;
            if (string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 120) return "Every field needs a label";
            var k = KeyFor(f, fieldIndex);
            if (k is "name" or "email" or "packageId" or "paymentMethod") return $"Field key '{k}' is reserved";
            if (!Regex.IsMatch(k, "^[a-zA-Z0-9_]{1,60}$") || !keys.Add(k)) return $"Field '{f.Label}' needs a unique key (letters, digits, underscore)";
            if (f.Type is not ("text" or "textarea" or "email" or "phone" or "number" or "date" or "select" or "radio" or "checkbox" or "file" or "image")) return $"Unknown field type '{f.Type}'";
            if (f.Type is "select" or "radio" or "checkbox" && string.IsNullOrWhiteSpace(f.Options)) return $"'{f.Label}' needs options";
        }
        foreach (var p in d.Packages ?? new()) if (string.IsNullOrWhiteSpace(p.Name) || p.Price < 0) return "Packages need a name and a non-negative price";
        return null;
    }

    /// Stable key for a field: the one the client sent, else a slug of the label, else "f<position>" (labels in Arabic have no latin letters).
    static string KeyFor(FieldDto f, int position)
    {
        if (!string.IsNullOrEmpty(f.Key)) return f.Key;
        var slug = Regex.Replace(f.Label.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        return slug.Length == 0 ? $"f{position}" : slug;
    }

    static void Apply(Event e, EventDto dto)
    {
        e.RegistrationDeadline = dto.RegistrationDeadline;
        e.Capacity = dto.Capacity;
        if (e.StartsAt != dto.StartsAt) { e.StartsAt = dto.StartsAt; }
        e.Place = string.IsNullOrWhiteSpace(dto.Place) ? null : dto.Place.Trim();
        e.TicketEnabled = dto.TicketEnabled;
        e.TicketTagline = string.IsNullOrWhiteSpace(dto.TicketTagline) ? null : dto.TicketTagline.Trim();
        e.TicketPostText = string.IsNullOrWhiteSpace(dto.TicketPostText) ? null : dto.TicketPostText.Trim();
        e.PaymentEnabled = dto.PaymentEnabled;
        if (dto.PaymentMethods is not null) e.PaymentMethodsJson = PayMethods.Serialize(dto.PaymentMethods);
        e.Name = dto.Name.Trim();
        e.Description = dto.Description;
        e.LogoUrl = dto.LogoUrl;
        e.IsOpen = dto.IsOpen;
        if (dto.AcceptanceSubject is not null) e.AcceptanceSubject = dto.AcceptanceSubject;
        if (dto.AcceptanceBody is not null) e.AcceptanceBody = dto.AcceptanceBody;
        if (dto.Fields is not null)
        {
            e.Fields.Clear();
            var n = 0;
            e.Fields.AddRange(dto.Fields.Select(f => new FormField
            { Key = KeyFor(f, ++n), Label = f.Label, Type = f.Type, Options = f.Options, Required = f.Required, Order = f.Order }));
        }
        if (dto.Packages is not null)
        {
            // Update packages in place: clearing them would give every package a new id and every
            // registration would lose the package (and with it the ticket type and the meal).
            var existing = e.Packages.ToList();
            var kept = new List<Package>();
            for (var i = 0; i < dto.Packages.Count; i++)
            {
                var p = dto.Packages[i];
                var name = (p.Name ?? "").Trim();
                // Id first (what the admin screen sends now), then the same name, then the same
                // position: renaming a package must reuse its row, or every registration pointing
                // at it loses the ticket type and the meal.
                var match = (p.Id is int pid ? existing.FirstOrDefault(x => x.Id == pid) : null)
                            ?? existing.FirstOrDefault(x => !kept.Contains(x) && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                            ?? (i < existing.Count && !kept.Contains(existing[i]) ? existing[i] : null);
                if (match is not null && !kept.Contains(match))
                {
                    match.Name = name;
                    match.Description = p.Description;
                    match.Price = p.Price;
                    kept.Add(match);
                }
                else
                {
                    e.Packages.Add(new Package { Name = name, Description = p.Description, Price = p.Price });
                }
            }
            foreach (var gone in existing.Where(x => !kept.Contains(x))) e.Packages.Remove(gone);
        }
    }
}

/// Payment methods are labels the admin controls per event. Attendees only say which one they plan to use.
public static class PayMethods
{
    static readonly System.Text.Json.JsonSerializerOptions Opts = new() { PropertyNameCaseInsensitive = true };
    static readonly List<PayMethodDto> Defaults = new()
    {
        new("instapay", "إنستا باي", true), new("vodafone", "فودافون كاش", true), new("cash", "كاش في الفعالية", true),
    };

    public static List<PayMethodDto> Read(Event e)
    {
        if (string.IsNullOrWhiteSpace(e.PaymentMethodsJson)) return Defaults.ToList();
        try { return System.Text.Json.JsonSerializer.Deserialize<List<PayMethodDto>>(e.PaymentMethodsJson, Opts) ?? Defaults.ToList(); }
        catch { return Defaults.ToList(); }
    }

    public static List<string> Enabled(Event e) => Read(e).Where(m => m.Enabled && !string.IsNullOrWhiteSpace(m.Label)).Select(m => m.Label.Trim()).Distinct().ToList();

    public static string Serialize(List<PayMethodDto> list)
    {
        var seen = new HashSet<string>();
        var clean = new List<PayMethodDto>();
        var i = 0;
        foreach (var m in list)
        {
            var label = (m.Label ?? "").Trim();
            if (label.Length == 0 || !seen.Add(label)) continue;
            i++;
            clean.Add(new PayMethodDto(string.IsNullOrWhiteSpace(m.Key) ? "m" + i : m.Key, label, m.Enabled));
        }
        return System.Text.Json.JsonSerializer.Serialize(clean);
    }
}
