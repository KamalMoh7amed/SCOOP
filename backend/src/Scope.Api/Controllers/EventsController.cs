using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Domain.Entities;

namespace Scope.Api.Controllers;

public record FieldDto(string Key, string Label, string Type, string? Options, bool Required, int Order);
public record PackageDto(string Name, string? Description, decimal Price);
public record EventDto(string Name, string? Description, string? LogoUrl, bool IsOpen,
    string? AcceptanceSubject, string? AcceptanceBody, List<FieldDto>? Fields, List<PackageDto>? Packages,
    DateTime? RegistrationDeadline = null, int? Capacity = null);

[ApiController, Route("api/events")]
public class EventsController(ScopeDb db) : ControllerBase
{
    static object Public(Event e) => new
    {
        e.Id, e.Name, e.Description, e.LogoUrl, e.IsOpen, e.RegistrationDeadline, e.Capacity,
        Fields = e.Fields.OrderBy(f => f.Order).Select(f => new { f.Key, f.Label, f.Type, f.Options, f.Required }),
        Packages = e.Packages.Select(p => new { p.Id, p.Name, p.Description, p.Price }),
    };

    // Public: open events
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var events = await db.Events.AsNoTracking().Include(e => e.Fields).Include(e => e.Packages)
            .Where(e => e.IsOpen && (e.RegistrationDeadline == null || e.RegistrationDeadline > DateTime.UtcNow)).OrderByDescending(e => e.Id).ToListAsync();
        return Ok(events.Select(Public));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var e = await db.Events.AsNoTracking().Include(x => x.Fields).Include(x => x.Packages).FirstOrDefaultAsync(x => x.Id == id);
        return e is null ? NotFound() : Ok(Public(e));
    }

    [HttpGet("admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminList() =>
        Ok(await db.Events.AsNoTracking().OrderByDescending(e => e.Id)
            .Select(e => new { e.Id, e.Name, e.LogoUrl, e.IsOpen, Registrations = db.Registrations.Count(r => r.EventId == e.Id) }).ToListAsync());

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(EventDto dto)
    {
        if (Validate(dto) is { } bad) return BadRequest(new { error = bad });
        var e = new Event();
        Apply(e, dto);
        db.Events.Add(e);
        await db.SaveChangesAsync();
        return Ok(new { e.Id });
    }

    [HttpPut("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, EventDto dto)
    {
        var e = await db.Events.Include(x => x.Fields).Include(x => x.Packages).FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        if (Validate(dto) is { } bad) return BadRequest(new { error = bad });
        Apply(e, dto);
        await db.SaveChangesAsync();
        return Ok(new { e.Id });
    }

    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var e = await db.Events.FindAsync(id);
        if (e is null) return NotFound();
        db.Events.Remove(e);
        await db.SaveChangesAsync();
        return NoContent();
    }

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
            var k = System.Text.RegularExpressions.Regex.Replace(f.Label.ToLowerInvariant(), "[^a-z0-9]+", "_");
            if (!string.IsNullOrEmpty(f.Key)) k = f.Key;
            if (k is "name" or "email" or "packageId" or "paymentMethod") return $"Field key '{k}' is reserved";
            if (!System.Text.RegularExpressions.Regex.IsMatch(k, "^[a-zA-Z0-9_]{1,60}$") || !keys.Add(k)) return $"Field '{f.Label}' needs a unique key (letters, digits, underscore)";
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
            { Key = string.IsNullOrEmpty(f.Key) ? System.Text.RegularExpressions.Regex.Replace(f.Label.ToLowerInvariant(), "[^a-z0-9]+", "_") : f.Key, Label = f.Label, Type = f.Type, Options = f.Options, Required = f.Required, Order = f.Order }));
        }
        if (dto.Packages is not null)
        {
            e.Packages.Clear();
            e.Packages.AddRange(dto.Packages.Select(p => new Package { Name = p.Name, Description = p.Description, Price = p.Price }));
        }
    }
}
