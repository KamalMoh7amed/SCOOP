using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Scope.Api.Data;
using Scope.Domain.Entities;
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
    static bool LooksLike(string ext, byte[] h) => ext switch
    {
        ".pdf" => h.Length > 4 && h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46,
        ".png" => h.Length > 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".jpg" or ".jpeg" => h.Length > 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".webp" => h.Length > 12 && h[0] == 0x52 && h[1] == 0x49 && h[8] == 0x57 && h[9] == 0x45,
        _ => false,
    };

    [HttpPost("api/events/{eventId:int}/register"), RequestSizeLimit(30_000_000), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("register")]
    public async Task<IActionResult> Register(int eventId, [FromForm] IFormCollection form)
    {
        var ev = await db.Events.Include(e => e.Fields).Include(e => e.Packages).FirstOrDefaultAsync(e => e.Id == eventId);
        if (ev is null) return NotFound();
        if (!ev.IsOpen) return BadRequest(new { error = "Registration is closed" });

        if (ev.RegistrationDeadline is not null && ev.RegistrationDeadline < DateTime.UtcNow) return BadRequest(new { error = "Registration deadline has passed" });
        if (ev.Capacity is not null && await db.Registrations.CountAsync(r => r.EventId == eventId) >= ev.Capacity) return BadRequest(new { error = "This event is full" });
        var name = form["name"].ToString().Trim();
        var mail = form["email"].ToString().Trim().ToLowerInvariant();
        if (name.Length is 0 or > 120 || !System.Net.Mail.MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || mail.Length > 200)
            return BadRequest(new { error = "Name and a valid email are required" });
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
                var head = new byte[16];
                await using (var rs = file.OpenReadStream()) { _ = await rs.ReadAsync(head); }
                if (!LooksLike(ext, head)) return BadRequest(new { error = $"{f.Label}: file content does not match its type" });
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
                if (v.Length > 500) return BadRequest(new { error = $"{f.Label} is too long" });
                if (f.Type == "phone" && v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, @"^\+?[0-9 \-]{7,20}$")) return BadRequest(new { error = $"{f.Label}: invalid phone number" });
                if (f.Type == "number" && v.Length > 0 && !decimal.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out _)) return BadRequest(new { error = $"{f.Label}: must be a number" });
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
                r.Id, r.Name, r.Email, Status = r.Status.ToString(), r.CreatedAt, r.PackageId, r.PaymentMethod, EmailSent = r.EmailSentAt != null, r.EmailError,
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
        return Ok(new { r.Id, Status = r.Status.ToString(), EmailSent = r.EmailSentAt != null, r.EmailError });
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

    // Uploaded ID files are private: only an admin can download them.
    [HttpGet("api/registrations/{id:int}/files/{key}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> File(int id, string key)
    {
        var r = await db.Registrations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        var data = r is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson);
        if (data is null || !data.TryGetValue(key, out var stored) || stored.Contains('/') || stored.Contains('\\') || stored.Contains(".."))
            return NotFound();
        var path = Path.Combine(env.ContentRootPath, "uploads", stored);
        if (!System.IO.File.Exists(path)) return NotFound();
        var type = Path.GetExtension(stored).ToLowerInvariant() switch
        { ".pdf" => "application/pdf", ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        Response.Headers["Content-Disposition"] = $"attachment; filename=\"{stored}\"";
        return PhysicalFile(path, type);
    }

    [HttpGet("api/events/{eventId:int}/registrations.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Csv(int eventId)
    {
        var ev = await db.Events.AsNoTracking().Include(e => e.Fields).FirstOrDefaultAsync(e => e.Id == eventId);
        if (ev is null) return NotFound();
        var rows = await db.Registrations.AsNoTracking().Where(r => r.EventId == eventId).OrderBy(r => r.CreatedAt).ToListAsync();
        var atts = await db.Attempts.AsNoTracking().Where(a => db.Quizzes.Any(z => z.Id == a.QuizId && z.EventId == eventId)).ToListAsync();
        var keys = ev.Fields.OrderBy(f => f.Order).Where(f => f.Type is not ("file" or "image")).ToList();
        static string Q(string? v)
        {
            v ??= ""; if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v; // block spreadsheet formula injection
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        var sb = new System.Text.StringBuilder("\uFEFF");
        sb.AppendLine(string.Join(",", new[] { "Name", "Email", "Status", "Created", "Quiz score", "Quiz exits" }.Concat(keys.Select(k => k.Label)).Select(Q)));
        foreach (var r in rows)
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson) ?? new();
            sb.AppendLine(string.Join(",", new[] { r.Name, r.Email, r.Status.ToString(), r.CreatedAt.ToString("u"), atts.FirstOrDefault(a => a.RegistrationId == r.Id)?.Score.ToString(), atts.FirstOrDefault(a => a.RegistrationId == r.Id)?.ExitCount.ToString() }.Concat(keys.Select(k => d.GetValueOrDefault(k.Key))).Select(Q)));
        }
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"registrations-{eventId}.csv");
    }

    [HttpPost("api/registrations/{id:int}/resend"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Resend(int id)
    {
        var r = await db.Registrations.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        if (r.Status != RegistrationStatus.Accepted) return Conflict(new { error = "Not accepted yet" });
        r.Status = RegistrationStatus.Pending; // AcceptOne re-sends the email
        await AcceptOne(r);
        return Ok(new { r.Id });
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
        Func<string, string> enc = System.Net.WebUtility.HtmlEncode!;
        var logo = string.IsNullOrEmpty(r.Event?.LogoUrl) ? "" : $"<img src=\"{enc(r.Event.LogoUrl)}\" height=\"60\" alt=\"\" /><br/>";
        var text = enc(r.Event?.AcceptanceBody ?? "").Replace("\n", "<br/>");
        var body = $"{logo}<p>{text}</p><p><a href=\"{link}\">{(rawToken is null ? "Log in" : "Create your password")}</a></p>";
        try
        {
            await email.SendAsync(r.Email, r.Event?.AcceptanceSubject ?? "Accepted", body);
            r.EmailSentAt = DateTime.UtcNow; r.EmailError = null;
        }
        catch (Exception ex)
        {
            r.EmailError = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
        }
        await db.SaveChangesAsync();
    }
}
