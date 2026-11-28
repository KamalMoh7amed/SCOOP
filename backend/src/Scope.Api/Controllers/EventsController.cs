using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Api.Domain;

namespace Scope.Api.Controllers;

public record FieldDto(string Key, string Label, string Type, string? Options, bool Required, int Order);
public record PackageDto(string Name, string? Description, decimal Price);
public record EventDto(string Name, string? Description, string? LogoUrl, bool IsOpen,
    string? AcceptanceSubject, string? AcceptanceBody, List<FieldDto>? Fields, List<PackageDto>? Packages);

[ApiController, Route("api/events")]
public class EventsController(ScopeDb db) : ControllerBase
{
    static object Public(Event e) => new
    {
        e.Id, e.Name, e.Description, e.LogoUrl, e.IsOpen,
        Fields = e.Fields.OrderBy(f => f.Order).Select(f => new { f.Key, f.Label, f.Type, f.Options, f.Required }),
        Packages = e.Packages.Select(p => new { p.Id, p.Name, p.Description, p.Price }),
    };

    // Public: open events
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var events = await db.Events.AsNoTracking().Include(e => e.Fields).Include(e => e.Packages)
            .Where(e => e.IsOpen).OrderByDescending(e => e.Id).ToListAsync();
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
        if (string.IsNullOrWhiteSpace(dto.Name)) return BadRequest(new { error = "Name is required" });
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

    static void Apply(Event e, EventDto dto)
    {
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
            { Key = f.Key, Label = f.Label, Type = f.Type, Options = f.Options, Required = f.Required, Order = f.Order }));
        }
        if (dto.Packages is not null)
        {
            e.Packages.Clear();
            e.Packages.AddRange(dto.Packages.Select(p => new Package { Name = p.Name, Description = p.Description, Price = p.Price }));
        }
    }
}
