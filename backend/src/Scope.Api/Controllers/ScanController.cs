using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Application.Common.Security;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Api.Controllers;

/// Gate and lunch-counter scanning: the scanner page posts the QR text here and gets back what to show on screen.
[ApiController]
public class ScanController : ControllerBase
{
    /// A ticket enters once at the gate, and takes a meal once at the lunch counter.
    public const string GateMode = "Gate";
    public const string MealMode = "Meal";

    public record ScanRequest(string? Payload, int? EventId, string? Scanner);
    public record ScannerDto(int Id, string Name, string Email);
    public record NewScannerDto(string Name, string Email, string Password);
    public record TicketInfoDto(string? TicketType, bool? Meal);
    public record DecisionRequest(string? Payload, int? EventId, string? Mode, bool Accept, string? Scanner);

    /// The gate label and the meal flag. A meal belongs only to a ticket whose payment is confirmed paid;
    /// anyone who still has to pay gets one when the payment is confirmed. The admin's override wins.
    static (string type, bool meal) Info(Registration r, Package? pkg)
    {
        var name = pkg?.Name ?? "";
        var type = r.TicketType;
        if (string.IsNullOrWhiteSpace(type))
            type = name.Contains('A') ? "A" : name.Contains('B') ? "B" : name;
        var meal = r.Meal ?? r.PaymentStatus is PaymentStatus.Confirmed or PaymentStatus.CashAtDoor;
        return (type ?? "", meal);
    }

    /// A scanner can name this device (for example "Door 1"); that name is what the next scanner sees.
    static string Label(string? device, string account)
    {
        var text = (device ?? "").Trim();
        return text.Length == 0 ? account : text[..Math.Min(text.Length, 40)];
    }

    static ScanLog NewLog(string code, int? regId, string result, string mode, int? eventId, int scannerId, string scannerName) => new()
    {
        Code = code.Length > 40 ? code[..40] : code,
        RegistrationId = regId,
        EventId = eventId,
        ScannerUserId = scannerId,
        ScannerName = scannerName,
        ScannedAt = DateTime.UtcNow,
        Result = result,
        Mode = mode,
        Overridden = result == "Override",
    };

    /// A ticket arrives either as the signed payload from the QR, or as the code printed on the ticket
    /// when the person at the door types it in. Both identify the same registration.
    static bool TryReadTicket(ITicketSigner signer, string raw, out string code)
    {
        if (signer.TryRead(raw, out code)) return true;
        var text = raw.Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();
        code = text;
        return text.Length is >= 8 and <= 16 && text.All(char.IsLetterOrDigit);
    }

    static async Task<string> ScannerNameAsync(ScopeDb db, int userId) =>
        await db.Users.Where(u => u.Id == userId).Select(u => u.Name).FirstOrDefaultAsync() ?? "scanner";

    // ---- Gate ----

    /// Live gate totals for one event: how many tickets went through and how many were turned away.
    [HttpGet("api/scan/stats"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> Stats([FromServices] ScopeDb db, [FromQuery] int eventId)
    {
        var rows = await db.ScanLogs.Where(s => s.EventId == eventId && s.Mode == GateMode)
            .GroupBy(s => s.Result).Select(g => new { result = g.Key, count = g.Count() }).ToListAsync();
        int Count(params string[] names) => rows.Where(r => names.Contains(r.result)).Sum(r => r.count);
        return Ok(new
        {
            eventId,
            validated = Count("Ok"),
            repeats = Count("RepeatAccepted"),
            rejected = Count("Duplicate", "DuplicateRejected", "NotAccepted", "WrongEvent", "Forged", "NotFound"),
        });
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
        var scannerName = Label(req.Scanner, await ScannerNameAsync(db, scannerId));
        var raw = (req.Payload ?? "").Trim();
        ScanLog Log(string code, int? regId, string result) => NewLog(code, regId, result, GateMode, req.EventId, scannerId, scannerName);

        if (raw.Length == 0) return BadRequest(new { error = "Empty scan" });

        if (!TryReadTicket(signer, raw, out var code))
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

        var first = await db.ScanLogs.Where(s => s.RegistrationId == reg.Id && s.Mode == GateMode && s.Result == "Ok")
            .OrderBy(s => s.ScannedAt).FirstOrDefaultAsync();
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

    // ---- Lunch counter ----

    /// Live lunch totals: meals handed out, meals an admin handed twice, and tickets turned away.
    [HttpGet("api/scan/meal/stats"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> MealStats([FromServices] ScopeDb db, [FromQuery] int eventId)
    {
        var rows = await db.ScanLogs.Where(s => s.EventId == eventId && s.Mode == MealMode)
            .Select(s => new { s.Result, s.RegistrationId }).ToListAsync();
        var served = rows.Where(r => r.Result is "Ok" or "Override" && r.RegistrationId != null)
            .Select(r => r.RegistrationId!.Value).Distinct().Count();
        var overrides = rows.Count(r => r.Result == "Override");
        var rejected = rows.Count(r => r.Result is "Duplicate" or "DuplicateRejected" or "NoMeal" or "NotAccepted" or "WrongEvent" or "Forged" or "NotFound");
        return Ok(new { eventId, served, overrides, rejected });
    }

    /// A meal ticket takes food once. The first scan records the meal; a second scan shows when it was used.
    [HttpPost("api/scan/meal"), Authorize(Roles = "Scanner,Admin")]
    public async Task<IActionResult> MealScan(ScanRequest req, [FromServices] ScopeDb db, [FromServices] ITicketSigner signer)
    {
        var scannerId = User.UserId();
        var scannerName = Label(req.Scanner, await ScannerNameAsync(db, scannerId));
        var raw = (req.Payload ?? "").Trim();
        ScanLog Log(string code, int? regId, string result) => NewLog(code, regId, result, MealMode, req.EventId, scannerId, scannerName);

        if (raw.Length == 0) return BadRequest(new { error = "Empty scan" });

        if (!TryReadTicket(signer, raw, out var code))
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

        if (!meal)
        {
            db.ScanLogs.Add(Log(code, reg.Id, "NoMeal"));
            await db.SaveChangesAsync();
            return Ok(new { result = "NoMeal", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal, packageName = pkg?.Name, eventName });
        }

        var taken = await db.ScanLogs
            .Where(s => s.RegistrationId == reg.Id && s.Mode == MealMode && (s.Result == "Ok" || s.Result == "Override"))
            .OrderBy(s => s.ScannedAt).FirstOrDefaultAsync();
        if (taken is not null)
        {
            db.ScanLogs.Add(Log(code, reg.Id, "Duplicate"));
            await db.SaveChangesAsync();
            return Ok(new
            {
                result = "Duplicate", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal,
                packageName = pkg?.Name, eventName, firstMealAt = taken.ScannedAt, firstMealBy = taken.ScannerName,
                overridden = taken.Result == "Override",
            });
        }

        var log = Log(code, reg.Id, "Ok");
        db.ScanLogs.Add(log);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two phones scanned the same ticket at the same moment: the unique index kept one meal, so show the first.
            db.ChangeTracker.Clear();
            var first = await db.ScanLogs
                .Where(s => s.RegistrationId == reg.Id && s.Mode == MealMode && (s.Result == "Ok" || s.Result == "Override"))
                .OrderBy(s => s.ScannedAt).FirstOrDefaultAsync();
            return Ok(new
            {
                result = "Duplicate", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal,
                packageName = pkg?.Name, eventName, firstMealAt = first?.ScannedAt, firstMealBy = first?.ScannerName,
                overridden = first?.Result == "Override",
            });
        }
        return Ok(new
        {
            result = "Ok", code, name = reg.Name, status = reg.Status.ToString(), ticketType = type, meal,
            packageName = pkg?.Name, mealAt = log.ScannedAt, mealBy = scannerName, eventName,
            amount = pkg?.Price ?? 0, paymentStatus = reg.PaymentStatus.ToString(),
        });
    }

    /// Admin decision on a repeated scan: accept it (it is added to the sheet) or reject it (the ticket was passed on).
    [HttpPost("api/scan/duplicate/decision"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> DecideDuplicate(DecisionRequest req, [FromServices] ScopeDb db, [FromServices] ITicketSigner signer)
    {
        var scannerId = User.UserId();
        var scannerName = Label(req.Scanner, await ScannerNameAsync(db, scannerId));
        var mode = req.Mode == MealMode ? MealMode : GateMode;
        var raw = (req.Payload ?? "").Trim();
        if (raw.Length == 0) return BadRequest(new { error = "Empty scan" });
        if (!TryReadTicket(signer, raw, out var code)) return BadRequest(new { error = "This is not a ticket for this event." });

        var reg = await db.Registrations.Include(r => r.Event).FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null) return NotFound(new { error = "This code is not registered." });
        if (req.EventId is int wanted && wanted > 0 && reg.EventId != wanted)
            return BadRequest(new { error = "This ticket is for another event." });
        if (reg.Status != RegistrationStatus.Accepted)
            return BadRequest(new { error = "This ticket is not accepted." });

        var pkg = reg.PackageId is int pid ? await db.Packages.FirstOrDefaultAsync(p => p.Id == pid) : null;
        var (type, meal) = Info(reg, pkg);
        if (mode == MealMode && !meal) return BadRequest(new { error = "This ticket has no meal." });

        var first = await db.ScanLogs
            .Where(s => s.RegistrationId == reg.Id && s.Mode == mode && (s.Result == "Ok" || s.Result == "Override" || s.Result == "RepeatAccepted"))
            .OrderBy(s => s.ScannedAt).FirstOrDefaultAsync();
        if (first is null) return BadRequest(new { error = "This ticket has not been scanned yet." });

        var result = req.Accept ? (mode == MealMode ? "Override" : "RepeatAccepted") : "DuplicateRejected";
        var log = NewLog(code, reg.Id, result, mode, req.EventId, scannerId, scannerName);
        db.ScanLogs.Add(log);
        await db.SaveChangesAsync();
        return Ok(new
        {
            result = "Ok", decision = req.Accept ? "Accepted" : "Rejected", mode, code, name = reg.Name,
            ticketType = type, meal, packageName = pkg?.Name, eventName = reg.Event?.Name,
            firstScanAt = first.ScannedAt, firstScanBy = first.ScannerName, decidedAt = log.ScannedAt, decidedBy = scannerName,
        });
    }

    /// The lunch sheet: every accepted attendee, whether the ticket carries a meal, and whether the food was taken.
    [HttpGet("api/events/{eventId:int}/meals"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Meals(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var mealScans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == MealMode && s.RegistrationId != null && (s.Result == "Ok" || s.Result == "Override"))
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var taken = mealScans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var overridden = mealScans.Where(s => s.Result == "Override").Select(s => s.RegistrationId!.Value).ToHashSet();
        var overrides = overridden.Count;
        var refused = await db.ScanLogs.AsNoTracking().CountAsync(s => s.Mode == MealMode && s.Result == "DuplicateRejected");
        var gateScans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == GateMode && s.Result == "Ok" && s.RegistrationId != null)
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var entered = gateScans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());

        var attendees = regs.Where(r => r.Status == RegistrationStatus.Accepted).ToList();
        var rows = attendees.Select(r =>
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            taken.TryGetValue(r.Id, out var scan);
            return new
            {
                id = r.Id, name = r.Name, email = r.Email, ticketType = type, meal, packageName = pkg?.Name, code = r.TicketCode,
                taken = scan is not null, takenAt = scan?.ScannedAt, takenBy = scan?.ScannerName,
                overridden = overridden.Contains(r.Id),
                present = entered.ContainsKey(r.Id), presentAt = entered.TryGetValue(r.Id, out var gate) ? gate.ScannedAt : (DateTime?)null,
            };
        }).OrderBy(x => x.name).ToList();

        var withMeal = rows.Where(r => r.meal).ToList();
        return Ok(new
        {
            total = rows.Count,
            attendedWithMeal = rows.Count(r => r.meal && r.present),
            withMeal = withMeal.Count,
            taken = withMeal.Count(r => r.taken),
            notTaken = withMeal.Count(r => !r.taken),
            overrides,
            refused,
            noMeal = rows.Count(r => !r.meal),
            rows,
        });
    }

    /// One-tap correction for a lunch queue that was scanned in gate mode: records the meal for every
    /// accepted attendee who has a meal and whose ticket entered the gate but has no meal yet.
    [HttpPost("api/events/{eventId:int}/meals/record-attended"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> RecordAttendedMeals(int eventId, [FromServices] ScopeDb db)
    {
        var scannerId = User.UserId();
        var scannerName = Label(null, await ScannerNameAsync(db, scannerId));
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Accepted).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var entered = (await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == GateMode && s.Result == "Ok" && s.RegistrationId != null)
            .Select(s => s.RegistrationId!.Value).Distinct().ToListAsync()).ToHashSet();
        var alreadyAte = (await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == MealMode && s.RegistrationId != null && (s.Result == "Ok" || s.Result == "Override"))
            .Select(s => s.RegistrationId!.Value).Distinct().ToListAsync()).ToHashSet();

        var now = DateTime.UtcNow;
        var added = 0;
        foreach (var r in regs)
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (_, meal) = Info(r, pkg);
            if (!meal || !entered.Contains(r.Id) || alreadyAte.Contains(r.Id)) continue;
            db.ScanLogs.Add(NewLog(r.TicketCode ?? "", r.Id, "Ok", MealMode, eventId, scannerId, scannerName + " (attended + meal)"));
            added++;
        }
        if (added > 0) await db.SaveChangesAsync();
        return Ok(new { recorded = added });
    }

    [HttpGet("api/events/{eventId:int}/meals.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> MealsCsv(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Accepted).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var mealScans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == MealMode && s.RegistrationId != null && (s.Result == "Ok" || s.Result == "Override"))
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var taken = mealScans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var overridden = mealScans.Where(s => s.Result == "Override").Select(s => s.RegistrationId!.Value).ToHashSet();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Name,Email,Ticket,Meal ticket,Food taken,Time,By,Override,Code");
        foreach (var r in regs.OrderBy(r => r.Name))
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            taken.TryGetValue(r.Id, out var scan);
            string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            sb.AppendLine(string.Join(',', Q(r.Name), Q(r.Email), Q(type), Q(meal ? "Yes" : "No"),
                Q(scan is null ? "No" : "Yes"), Q(scan?.ScannedAt.ToString("u")), Q(scan?.ScannerName),
                Q(overridden.Contains(r.Id) ? "Yes" : "No"), Q(r.TicketCode)));
        }
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"meals-{eventId}.csv");
    }

    /// Recent scans, newest first, for the attendance screen and for checking what happened at the gate.
    [HttpGet("api/scans"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Recent([FromServices] ScopeDb db, [FromQuery] int? eventId, [FromQuery] string? mode, [FromQuery] int limit = 200)
    {
        var q = db.ScanLogs.AsNoTracking().AsQueryable();
        if (eventId is int eid)
        {
            var ids = db.Registrations.Where(r => r.EventId == eid).Select(r => r.Id);
            q = q.Where(s => s.RegistrationId != null && ids.Contains(s.RegistrationId.Value));
        }
        if (!string.IsNullOrWhiteSpace(mode)) q = q.Where(s => s.Mode == mode);
        var rows = await q.OrderByDescending(s => s.ScannedAt).Take(Math.Clamp(limit, 1, 1000)).ToListAsync();
        return Ok(rows.Select(s => new { s.Id, s.Code, s.RegistrationId, s.ScannerName, s.ScannedAt, s.Result, s.Mode, s.Overridden }));
    }

    /// Attendance for one event: who came, split by ticket type and by meal, plus the rows for the table.
    [HttpGet("api/events/{eventId:int}/attendance"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Attendance(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var scans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == GateMode && s.Result == "Ok" && s.RegistrationId != null)
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var firstScan = scans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var mealScans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == MealMode && s.RegistrationId != null && (s.Result == "Ok" || s.Result == "Override"))
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var mealTaken = mealScans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var mealOverridden = mealScans.Where(s => s.Result == "Override").Select(s => s.RegistrationId!.Value).ToHashSet();
        var repeats = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == GateMode && s.Result == "RepeatAccepted" && s.RegistrationId != null)
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var repeatBy = repeats.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var repeatsRejected = await db.ScanLogs.AsNoTracking()
            .CountAsync(s => s.Mode == GateMode && s.Result == "DuplicateRejected" && s.RegistrationId != null);

        var attendees = regs.Where(r => r.Status == RegistrationStatus.Accepted).ToList();
        var rows = attendees.Select(r =>
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            firstScan.TryGetValue(r.Id, out var scan);
            mealTaken.TryGetValue(r.Id, out var food);
            repeatBy.TryGetValue(r.Id, out var repeat);
            return new
            {
                id = r.Id, name = r.Name, email = r.Email, ticketType = type, meal,
                packageName = pkg?.Name, code = r.TicketCode,
                present = scan is not null, presentAt = scan?.ScannedAt, presentBy = scan?.ScannerName,
                foodTaken = food is not null, foodAt = food?.ScannedAt, foodBy = food?.ScannerName,
                foodOverridden = mealOverridden.Contains(r.Id),
                repeatAccepted = repeat is not null, repeatAt = repeat?.ScannedAt, repeatBy = repeat?.ScannerName,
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
            foodTotal = rows.Count(r => r.meal),
            foodTaken = rows.Count(r => r.meal && r.foodTaken),
            foodNotTaken = rows.Count(r => r.meal && !r.foodTaken),
            repeatsAccepted = rows.Count(r => r.repeatAccepted),
            repeatsRejected,
            byType = types,
            rows,
        });
    }

    [HttpGet("api/events/{eventId:int}/attendance.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AttendanceCsv(int eventId, [FromServices] ScopeDb db)
    {
        var regs = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Accepted).ToListAsync();
        var pkgs = await db.Packages.AsNoTracking().Where(p => p.EventId == eventId).ToListAsync();
        var scans = await db.ScanLogs.AsNoTracking().Where(s => s.Mode == GateMode && s.Result == "Ok" && s.RegistrationId != null).ToListAsync();
        var firstScan = scans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(x => x.ScannedAt).First());
        var mealScans = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == MealMode && s.RegistrationId != null && (s.Result == "Ok" || s.Result == "Override"))
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var mealTaken = mealScans.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var mealOverridden = mealScans.Where(s => s.Result == "Override").Select(s => s.RegistrationId!.Value).ToHashSet();
        var repeats = await db.ScanLogs.AsNoTracking()
            .Where(s => s.Mode == GateMode && s.Result == "RepeatAccepted" && s.RegistrationId != null)
            .OrderBy(s => s.ScannedAt).ToListAsync();
        var repeatBy = repeats.GroupBy(s => s.RegistrationId!.Value).ToDictionary(g => g.Key, g => g.First());
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Name,Email,Ticket,Meal ticket,Code,Present,Scanned at,Scanned by,Repeat accepted at,Food taken,Food at,Food by");
        foreach (var r in regs.OrderBy(r => r.Name))
        {
            var pkg = pkgs.FirstOrDefault(p => p.Id == r.PackageId);
            var (type, meal) = Info(r, pkg);
            firstScan.TryGetValue(r.Id, out var scan);
            mealTaken.TryGetValue(r.Id, out var food);
            repeatBy.TryGetValue(r.Id, out var repeat);
            string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            sb.AppendLine(string.Join(',', Q(r.Name), Q(r.Email), Q(type), Q(meal ? "Yes" : "No"), Q(r.TicketCode),
                Q(scan is null ? "No" : "Yes"), Q(scan?.ScannedAt.ToString("u")), Q(scan?.ScannerName),
                Q(repeat?.ScannedAt.ToString("u")),
                Q(food is null ? "No" : "Yes"), Q(food?.ScannedAt.ToString("u")), Q(food?.ScannerName)));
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
