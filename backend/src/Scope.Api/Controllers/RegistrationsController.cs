using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Api.Domain;
using Scope.Api.Services;

namespace Scope.Api.Controllers;

// mode: "first_n" (N = first N pending by time) | "field_equals" (Key, Value) | "all"
public record AcceptRule(string Mode, int? N, string? Key, string? Value);

[ApiController]
public class RegistrationsController(ScopeDb db, IEmailSender email, IConfiguration cfg, IWebHostEnvironment env) : ControllerBase
{
    static readonly string[] AllowedExt = [".pdf", ".png", ".jpg", ".jpeg", ".webp"];
    const long MaxFile = 5 * 1024 * 1024;

    // Public registration: no account needed
    [HttpPost("api/events/{eventId:int}/register"), RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> Register(int eventId, [FromForm] IFormCollection form)
    {
        var ev = await db.Events.Include(e => e.Fields).Include(e => e.Packages).FirstOrDefaultAsync(e => e.Id == eventId);
        if (ev is null) return NotFound();
        if (!ev.IsOpen) return BadRequest(new { error = "Registration is closed" });

        var name = form["name"].ToString().Trim();
        var mail = form["email"].ToString().Trim().ToLowerInvariant();
        if (name.Length == 0 || !mail.Contains('@')) return BadRequest(new { error = "Name and a valid email are required" });
        if (await db.Registrations.AnyAsync(r => r.EventId == eventId && r.Email == mail))
            return Conflict(new { error = "This email is already registered for this event" });

        int? packageId = null;
        if (int.TryParse(form["packageId"], out var pid))
        {
            if (!ev.Packages.Any(p => p.Id == pid)) return BadRequest(new { error = "Unknown package" });
            packageId = pid;
        }
        else if (ev.Packages.Count > 0) return BadRequest(new { error = "Choose a package" });

        var data = new Dictionary<string, string>();
        foreach (var f in ev.Fields.OrderBy(f => f.Order))
        {
            if (f.Type is "file" or "image")
            {
                var file = form.Files.GetFile(f.Key);
                if (file is null || file.Length == 0)
                {
                    if (f.Required) return BadRequest(new { error = $"{f.Label} is required" });
                    continue;
                }
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (!AllowedExt.Contains(ext) || file.Length > MaxFile)
                    return BadRequest(new { error = $"{f.Label}: PDF or image up to 5MB only" });
                var dir = Path.Combine(env.ContentRootPath, "uploads");
                Directory.CreateDirectory(dir);
                var stored = $"{Guid.NewGuid():N}{ext}";
                await using var fs = System.IO.File.Create(Path.Combine(dir, stored));
                await file.CopyToAsync(fs);
                data[f.Key] = stored;
            }
            else
            {
                var v = form[f.Key].ToString().Trim();
                if (v.Length == 0 && f.Required) return BadRequest(new { error = $"{f.Label} is required" });
                if (f.Type == "select" && v.Length > 0 && !(f.Options ?? "").Split(',').Select(o => o.Trim()).Contains(v))
                    return BadRequest(new { error = $"{f.Label}: invalid choice" });
                if (v.Length > 0) data[f.Key] = v;
            }
        }

        db.Registrations.Add(new Registration
        {
            EventId = eventId, Name = name, Email = mail, DataJson = JsonSerializer.Serialize(data),
            PackageId = packageId, PaymentMethod = form["paymentMethod"].ToString(),
        });
        await db.SaveChangesAsync();
        return Ok(new { message = "Registered. You will get an email if you are accepted." });
    }

    [HttpGet("api/events/{eventId:int}/registrations"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> List(int eventId, RegistrationStatus? status)
    {
        var q = db.Registrations.AsNoTracking().Where(r => r.EventId == eventId);
        if (status is not null) q = q.Where(r => r.Status == status);
        var rows = await q.OrderBy(r => r.CreatedAt).ToListAsync();
        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId)).ToListAsync();
        return Ok(rows.Select(r =>
        {
            var a = attempts.FirstOrDefault(x => x.RegistrationId == r.Id);
            return new
            {
                r.Id, r.Name, r.Email, Status = r.Status.ToString(), r.CreatedAt, r.PackageId, r.PaymentMethod,
                Data = JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson),
                Quiz = a is null ? null : new { a.ExitCount, a.Score, Finished = a.FinishedAt != null },
            };
        }));
    }

    [HttpPost("api/registrations/{id:int}/accept"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Accept(int id)
    {
        var r = await db.Registrations.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        await AcceptOne(r);
        return Ok(new { r.Id, Status = r.Status.ToString() });
    }

    [HttpPost("api/registrations/{id:int}/reject"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reject(int id)
    {
        var r = await db.Registrations.FindAsync(id);
        if (r is null) return NotFound();
        if (r.Status == RegistrationStatus.Accepted) return Conflict(new { error = "Already accepted" });
        r.Status = RegistrationStatus.Rejected; r.DecidedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { r.Id, Status = r.Status.ToString() });
    }

    [HttpPost("api/events/{eventId:int}/accept-by-rule"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AcceptByRule(int eventId, AcceptRule rule)
    {
        var pending = await db.Registrations.Include(r => r.Event)
            .Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Pending).OrderBy(r => r.CreatedAt).ToListAsync();
        IEnumerable<Registration> chosen = rule.Mode switch
        {
            "all" => pending,
            "first_n" when rule.N is > 0 => pending.Take(rule.N.Value),
            "field_equals" when !string.IsNullOrEmpty(rule.Key) => pending.Where(r =>
                (JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson)?.GetValueOrDefault(rule.Key) ?? "")
                    .Equals(rule.Value ?? "", StringComparison.OrdinalIgnoreCase)),
            _ => throw new BadHttpRequestException("Invalid rule"),
        };
        var list = chosen.ToList();
        foreach (var r in list) await AcceptOne(r);
        return Ok(new { accepted = list.Count });
    }

    async Task AcceptOne(Registration r)
    {
        if (r.Status == RegistrationStatus.Accepted) return;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == r.Email);
        if (user is null)
        {
            user = new AppUser { Email = r.Email, Role = Role.User };
            db.Users.Add(user);
        }
        string? rawToken = null;
        if (user.PasswordHash is null)
        {
            rawToken = TokenService.NewSetupToken();
            user.SetupToken = TokenService.HashToken(rawToken);
            user.SetupTokenExpiresAt = DateTime.UtcNow.AddDays(7);
        }
        await db.SaveChangesAsync();
        r.UserId = user.Id; r.Status = RegistrationStatus.Accepted; r.DecidedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var baseUrl = cfg["App:FrontendUrl"] ?? "http://localhost:5173";
        var link = rawToken is null ? $"{baseUrl}/login" : $"{baseUrl}/set-password?token={rawToken}";
        var logo = string.IsNullOrEmpty(r.Event?.LogoUrl) ? "" : $"<img src=\"{System.Net.WebUtility.HtmlEncode(r.Event.LogoUrl)}\" height=\"60\" /><br/>";
        var body = $"{logo}<p>{System.Net.WebUtility.HtmlEncode(r.Event?.AcceptanceBody ?? "")}</p><p><a href=\"{link}\">{(rawToken is null ? "Log in" : "Create your password")}</a></p>";
        await email.SendAsync(r.Email, r.Event?.AcceptanceSubject ?? "Accepted", body);
    }
}
