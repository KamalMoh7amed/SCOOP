using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Application.Common.Security;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Api.Controllers;

/// Gate scanning: the scanner page posts the QR text here and gets back what to show on screen.
[ApiController]
public class ScanController : ControllerBase
{
    public record ScanRequest(string? Payload, int? EventId);
    public record ScannerDto(int Id, string Name, string Email);
    public record NewScannerDto(string Name, string Email, string Password);
    public record TicketInfoDto(string? TicketType, bool? Meal);

    /// The gate label and the meal flag: the admin's override when set, otherwise the package decides.
    static (string type, bool meal) Info(Registration r, Package? pkg)
    {
        var name = pkg?.Name ?? "";
        var desc = pkg?.Description ?? "";
        var type = r.TicketType;
        if (string.IsNullOrWhiteSpace(type))
            type = name.Contains('A') ? "A" : name.Contains('B') ? "B" : name;
        var meal = r.Meal ?? (desc.Contains("meal", StringComparison.OrdinalIgnoreCase)
                              || desc.Contains("lunch", StringComparison.OrdinalIgnoreCase)
                              || desc.Contains("غداء") || desc.Contains("أكل"));
        return (type ?? "", meal);
    }

    /// Live gate totals for one event: how many tickets went through and how many were turned away.
    [HttpGet("api/scan/stats"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> Stats([FromServices] ScopeDb db, [FromQuery] int eventId)
    {
        var rows = await db.ScanLogs.Where(s => s.EventId == eventId)
            .GroupBy(s => s.Result).Select(g => new { result = g.Key, count = g.Count() }).ToListAsync();
        var ok = rows.Where(r => r.result == "Ok").Sum(r => r.count);
        return Ok(new { eventId, validated = ok, rejected = rows.Where(r => r.result != "Ok").Sum(r => r.count) });
    }

    /// Events a gate can scan for: those with at least one accepted registration, newest first.
    [HttpGet("api/scan/events"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> ScanEvents([FromServices] ScopeDb db) =>
        Ok(await db.Events.Where(e => db.Registrations.Any(r => r.EventId == e.Id && r.Status == RegistrationStatus.Accepted))
            .OrderByDescending(e => e.Id)
            .Select(e => new { id = e.Id, name = e.Name, startsAt = e.StartsAt })
            .ToListAsync());

    [HttpPost("api/scan"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> Scan(ScanRequest req, [FromServices] ScopeDb db, [FromServices] ITicketSigner signer)
    {
        var scannerId = User.UserId();
        var scannerName = await db.Users.Where(u => u.Id == scannerId).Select(u => u.Name).FirstOrDefaultAsync() ?? "scanner";
        var raw = (req.Payload ?? "").Trim();
        ScanLog Log(string code, int? regId, string result, int? eventId = null) => new()
        {
            Code = code.Length > 40 ? code[..40] : code,
            RegistrationId = regId,
            EventId = eventId ?? req.EventId,
            ScannerUserId = scannerId,
            ScannerName = scannerName,
            ScannedAt = DateTime.UtcNow,
            Result = result,
        };

        if (raw.Length == 0) return BadRequest(new { error = "Empty scan" });

        if (!signer.TryRead(raw, out var code))
        {
            db.ScanLogs.Add(Log(raw, null, "Forged"));
            await db.SaveChangesAsync();
            return Ok(new { result = "Forged", code });
        }

        var reg = await db.Registrations.Include(r => r.Event).FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null)
        {
            db.ScanLogs.Add(Log(code, null, "NotFound"));
            await db.SaveChangesAsync();
            return Ok(new { result = "NotFound", code });
        }

        var pkg = reg.PackageId is int pid ? await db.Packages.FirstOrDefaultAsync(p => p.Id == pid) : null;
        var (type, meal) = Info(reg, pkg);
        var eventName = reg.Event?.Name;

        if (req.EventId is int wanted && wanted > 0 && reg.EventId != wanted)
        {
            db.ScanLogs.Add(Log(code, reg.Id, "WrongEvent"));
            await db.SaveChangesAsync();
            return Ok(new { result = "WrongEvent", code, name = reg.Name, eventName, ticketType = type, meal, packageName = pkg?.Name });
        }

        if (reg.Status != RegistrationStatus.Accepted)
        {
            db.ScanLogs.Add(Log(code, reg.Id, "NotAccepted"));
            await db.SaveChangesAsync();
            return Ok(new { result = "NotAccepted", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal, packageName = pkg?.Name, eventName });
        }

        var first = await db.ScanLogs.Where(s => s.RegistrationId == reg.Id && s.Result == "Ok").OrderBy(s => s.ScannedAt).FirstOrDefaultAsync();
        if (first is not null)
        {
            db.ScanLogs.Add(Log(code, reg.Id, "Duplicate"));
            await db.SaveChangesAsync();
            return Ok(new
            {
                result = "Duplicate", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal,
                packageName = pkg?.Name, firstScannedAt = first.ScannedAt, firstScannedBy = first.ScannerName, eventName,
            });
        }

        var log = Log(code, reg.Id, "Ok");
        db.ScanLogs.Add(log);
        await db.SaveChangesAsync();
        return Ok(new
        {
            result = "Ok", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal,
            packageName = pkg?.Name, scannedAt = log.ScannedAt, scannedBy = scannerName, eventName,
        });
    }

    /// Recent scans, newest first, for the attendance screen and for checking what happened at the gate.
    [HttpGet("api/scans"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Recent([FromServices] ScopeDb db, [FromQuery] int? eventId, [FromQuery] int limit = 200)
    {
        var q = db.ScanLogs.AsNoTracking().AsQueryable();
        if (eventId is int eid)
        {
            var ids = db.Registrations.Where(r => r.EventId == eid).Select(r => r.Id);
            q = q.Where(s => s.RegistrationId != null && ids.Contains(s.RegistrationId.Value));
        }
        var rows = await q.OrderByDescending(s => s.ScannedAt).Take(Math.Clamp(limit, 1, 1000)).ToListAsync();
        return Ok(rows.Select(s => new { s.Id, s.Code, s.RegistrationId, s.ScannerName, s.ScannedAt, s.Result }));
    }

    /// Attendance for one event: who came, split by ticket type and by meal, plus the rows for the table.
    [HttpGet("api/events/{eventId:int}/attendance"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Attendance(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var scans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Result == "Ok" && s.RegistrationId != null)
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var firstScan = scans.GroupBy(s => s.RegistrationId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var attendees = regs.Where(r => r.Status == RegistrationStatus.Accepted).ToList();
        var rows = attendees.Select(r =>
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            firstScan.TryGetValue(r.Id, out var scan);
            return new
            {
                id = r.Id, name = r.Name, email = r.Email, ticketType = type, meal,
                packageName = pkg?.Name, code = r.TicketCode,
                present = scan is not null, presentAt = scan?.ScannedAt, presentBy = scan?.ScannerName,
            };
        }).OrderByDescending(x => x.present).ThenBy(x => x.name).ToList();

        var types = rows.GroupBy(r => r.ticketType).Select(g => new
        {
            type = g.Key,
            total = g.Count(),
            present = g.Count(r => r.present),
        }).OrderBy(g => g.type).ToList();

        return Ok(new
        {
            total = rows.Count,
            present = rows.Count(r => r.present),
            absent = rows.Count(r => !r.present),
            mealTotal = rows.Count(r => r.meal),
            mealPresent = rows.Count(r => r.meal && r.present),
            noMealTotal = rows.Count(r => !r.meal),
            noMealPresent = rows.Count(r => !r.meal && r.present),
            byType = types,
            rows,
        });
    }

    [HttpGet("api/events/{eventId:int}/attendance.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AttendanceCsv(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Accepted).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var scans = await db.ScanLogs.AsNoTracking().Where(s => s.Result == "Ok" && s.RegistrationId != null).ToListAsync();
        var firstScan = scans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(x => x.ScannedAt).First());
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Name,Email,Ticket,Meal,Code,Present,Scanned at,Scanned by");
        foreach (var r in regs.OrderBy(r => r.Name))
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            firstScan.TryGetValue(r.Id, out var scan);
            string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            sb.AppendLine(string.Join(',', Q(r.Name), Q(r.Email), Q(type), Q(meal ? "Yes" : "No"), Q(r.TicketCode),
                Q(scan is null ? "No" : "Yes"), Q(scan?.ScannedAt.ToString("u")), Q(scan?.ScannerName)));
        }
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"attendance-{eventId}.csv");
    }

    // ---- Scanner accounts (admin only) ----

    [HttpGet("api/admin/scanners"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Scanners([FromServices] ScopeDb db) =>
        Ok(await db.Users.Where(u => u.Role == Role.Scanner).OrderBy(u => u.Name)
            .Select(u => new ScannerDto(u.Id, u.Name, u.Email)).ToListAsync());

    [HttpPost("api/admin/scanners"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddScanner(NewScannerDto dto, [FromServices] ScopeDb db)
    {
        var email = (dto.Email ?? "").Trim().ToLowerInvariant();
        var name = (dto.Name ?? "").Trim();
        if (name.Length == 0) return BadRequest(new { error = "Name is required" });
        if (!email.Contains('@') || email.Length < 5) return BadRequest(new { error = "A valid email is required" });
        if (!PasswordPolicy.IsValid(dto.Password ?? "", out var why)) return BadRequest(new { error = why });
        if (await db.Users.AnyAsync(u => u.Email == email)) return Conflict(new { error = "This email already has an account" });
        var user = new AppUser { Name = name, Email = email, Role = Role.Scanner, PasswordHash = PasswordHasher.Hash(dto.Password!) };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Ok(new ScannerDto(user.Id, user.Name, user.Email));
    }

    [HttpDelete("api/admin/scanners/{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> RemoveScanner(int id, [FromServices] ScopeDb db)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == Role.Scanner);
        if (user is null) return NotFound();
        db.Users.Remove(user);            // the scan log keeps the name, so history survives
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// Admin override of one attendee's gate label and meal flag (empty type / null meal = back to the package).
    [HttpPost("api/registrations/{id:int}/ticket-info"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetTicketInfo(int id, TicketInfoDto dto, [FromServices] ScopeDb db)
    {
        var reg = await db.Registrations.FirstOrDefaultAsync(r => r.Id == id);
        if (reg is null) return NotFound();
        var type = (dto.TicketType ?? "").Trim().ToUpperInvariant();
        reg.TicketType = type.Length == 0 ? null : type[..Math.Min(type.Length, 4)];
        reg.Meal = dto.Meal;
        await db.SaveChangesAsync();
        var pkg = reg.PackageId is int pid ? await db.Packages.FirstOrDefaultAsync(p => p.Id == pid) : null;
        var (t, m) = Info(reg, pkg);
        return Ok(new { ticketType = t, meal = m });
    }
}
