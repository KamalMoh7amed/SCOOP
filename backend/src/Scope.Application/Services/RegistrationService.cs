using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;

namespace Scope.Application.Services;

public class RegistrationService(
    IRegistrationRepository registrations,
    IEventRepository events,
    IQuizRepository quizzes,
    IUserRepository users,
    IEmailSender email,
    IFileStorage files,
    IOptions<AppOptions> app,
    ILogger<RegistrationService> log)
{
    static readonly string[] AllowedExt = [".pdf", ".png", ".jpg", ".jpeg", ".webp"];
    static readonly string[] CsvFixedHeaders = ["Name", "Email", "Status", "Created", "Quiz score", "Quiz exits"];
    const long MaxFile = 5 * 1024 * 1024;

    static bool LooksLike(string ext, byte[] h) => ext switch
    {
        ".pdf" => h.Length > 4 && h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46,
        ".png" => h.Length > 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".jpg" or ".jpeg" => h.Length > 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".webp" => h.Length > 12 && h[0] == 0x52 && h[1] == 0x49 && h[8] == 0x57 && h[9] == 0x45,
        _ => false,
    };

    // Public registration: no account needed
    public async Task<ServiceResult<MessageDto>> Register(int eventId, RegisterSubmission submission)
    {
        var ev = await events.FindAsync(eventId);
        if (ev is null) return ServiceResult<MessageDto>.NotFound();
        if (!ev.IsOpen) return ServiceResult<MessageDto>.BadRequest("Registration is closed");

        if (ev.RegistrationDeadline is not null && ev.RegistrationDeadline < DateTime.UtcNow)
            return ServiceResult<MessageDto>.BadRequest("Registration deadline has passed");
        if (ev.Capacity is not null && await registrations.CountByEventAsync(eventId) >= ev.Capacity)
            return ServiceResult<MessageDto>.BadRequest("This event is full");
        string Get(string key) => submission.Values.TryGetValue(key, out var v) ? v : "";
        var name = Get("name").Trim();
        var mail = Get("email").Trim().ToLowerInvariant();
        if (name.Length is 0 or > 120 || !System.Net.Mail.MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || mail.Length > 200)
            return ServiceResult<MessageDto>.BadRequest("Name and a valid email are required");
        if (await registrations.ExistsAsync(eventId, mail))
            return ServiceResult<MessageDto>.Conflict("This email is already registered for this event");

        int? packageId = null;
        if (int.TryParse(Get("packageId"), out var pid))
        {
            if (!ev.Packages.Any(p => p.Id == pid)) return ServiceResult<MessageDto>.BadRequest("Unknown package");
            packageId = pid;
        }
        else if (ev.Packages.Count > 0) return ServiceResult<MessageDto>.BadRequest("Choose a package");

        var data = new Dictionary<string, string>();
        foreach (var f in ev.Fields.OrderBy(f => f.Order))
        {
            if (f.Type is "file" or "image")
            {
                var file = submission.Files.FirstOrDefault(x => x.Key == f.Key);
                if (file is null || file.Length == 0)
                {
                    if (f.Required) return ServiceResult<MessageDto>.BadRequest($"{f.Label} is required");
                    continue;
                }
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (!AllowedExt.Contains(ext) || file.Length > MaxFile)
                    return ServiceResult<MessageDto>.BadRequest($"{f.Label}: PDF or image up to 5MB only");
                var head = new byte[16];
                await using (var rs = file.Open()) { _ = await rs.ReadAsync(head); }
                if (!LooksLike(ext, head)) return ServiceResult<MessageDto>.BadRequest($"{f.Label}: file content does not match its type");
                await using var content = file.Open();
                data[f.Key] = await files.SaveAsync(content, ext);
            }
            else
            {
                var v = Get(f.Key).Trim();
                if (v.Length > 500) return ServiceResult<MessageDto>.BadRequest($"{f.Label} is too long");
                if (f.Type == "phone" && v.Length > 0 && !Regex.IsMatch(v, @"^\+?[0-9 \-]{7,20}$")) return ServiceResult<MessageDto>.BadRequest($"{f.Label}: invalid phone number");
                if (f.Type == "number" && v.Length > 0 && !decimal.TryParse(v, CultureInfo.InvariantCulture, out _)) return ServiceResult<MessageDto>.BadRequest($"{f.Label}: must be a number");
                if (v.Length == 0 && f.Required) return ServiceResult<MessageDto>.BadRequest($"{f.Label} is required");
                if (f.Type == "select" && v.Length > 0 && !(f.Options ?? "").Split(',').Select(o => o.Trim()).Contains(v))
                    return ServiceResult<MessageDto>.BadRequest($"{f.Label}: invalid choice");
                if (v.Length > 0) data[f.Key] = v;
            }
        }

        registrations.Add(new Registration
        {
            EventId = eventId, Name = name, Email = mail, DataJson = JsonSerializer.Serialize(data),
            PackageId = packageId, PaymentMethod = Get("paymentMethod"),
        });
        await registrations.SaveChangesAsync();
        return ServiceResult<MessageDto>.Ok(new MessageDto("Registered. You will get an email if you are accepted."));
    }

    public async Task<List<RegistrationRowDto>> List(int eventId, RegistrationStatus? status)
    {
        var rows = await registrations.ListByEventAsync(eventId, status);
        var attempts = await quizzes.ListAttemptsByEventAsync(eventId);
        return rows.Select(r =>
        {
            var a = attempts.FirstOrDefault(x => x.RegistrationId == r.Id);
            return new RegistrationRowDto
            {
                Id = r.Id, Name = r.Name, Email = r.Email, Status = r.Status.ToString(), CreatedAt = r.CreatedAt,
                PackageId = r.PackageId, PaymentMethod = r.PaymentMethod, EmailSent = r.EmailSentAt != null, EmailError = r.EmailError,
                Data = JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson),
                Quiz = a is null ? null : new QuizSummaryDto(a.ExitCount, a.Score, a.FinishedAt != null),
            };
        }).ToList();
    }

    public async Task<ServiceResult<AcceptResultDto>> Accept(int id)
    {
        var r = await registrations.FindWithEventAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        await AcceptOne(r);
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString(), EmailSent = r.EmailSentAt != null, EmailError = r.EmailError });
    }

    public async Task<ServiceResult<AcceptResultDto>> Reject(int id)
    {
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.Status == RegistrationStatus.Accepted) return ServiceResult<AcceptResultDto>.Conflict("Already accepted");
        r.Status = RegistrationStatus.Rejected; r.DecidedAt = DateTime.UtcNow;
        await registrations.SaveChangesAsync();
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString() });
    }

    public async Task<ServiceResult<AcceptedCountDto>> AcceptByRule(int eventId, AcceptRule rule)
    {
        var pending = await registrations.ListPendingAsync(eventId);
        IEnumerable<Registration>? chosen = rule.Mode switch
        {
            "all" => pending,
            "first_n" when rule.N is > 0 => pending.Take(rule.N.Value),
            "field_equals" when !string.IsNullOrEmpty(rule.Key) => pending.Where(r =>
                (JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson)?.GetValueOrDefault(rule.Key) ?? "")
                    .Equals(rule.Value ?? "", StringComparison.OrdinalIgnoreCase)),
            _ => null,
        };
        if (chosen is null) return ServiceResult<AcceptedCountDto>.BadRequest("Invalid rule");
        var list = chosen.ToList();
        foreach (var r in list) await AcceptOne(r);
        return ServiceResult<AcceptedCountDto>.Ok(new AcceptedCountDto(list.Count));
    }

    // Uploaded ID files are private: only an admin can download them (enforced at the controller).
    public async Task<ServiceResult<StoredFileDto>> GetFile(int id, string key)
    {
        var r = await registrations.FindReadOnlyAsync(id);
        var data = r is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson);
        if (data is null || !data.TryGetValue(key, out var stored)) return ServiceResult<StoredFileDto>.NotFound();
        var path = files.GetFullPath(stored);
        if (path is null) return ServiceResult<StoredFileDto>.NotFound();
        var type = Path.GetExtension(stored).ToLowerInvariant() switch
        { ".pdf" => "application/pdf", ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        return ServiceResult<StoredFileDto>.Ok(new StoredFileDto(path, type, stored));
    }

    public async Task<ServiceResult<FileContentDto>> Csv(int eventId)
    {
        var ev = await events.FindReadOnlyAsync(eventId);
        if (ev is null) return ServiceResult<FileContentDto>.NotFound();
        var rows = await registrations.ListByEventAsync(eventId, null);
        var atts = await quizzes.ListAttemptsByEventAsync(eventId);
        var keys = ev.Fields.OrderBy(f => f.Order).Where(f => f.Type is not ("file" or "image")).ToList();
        static string Q(string? v)
        {
            v ??= ""; if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v; // block spreadsheet formula injection
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        var sb = new StringBuilder("\uFEFF");
        sb.AppendLine(string.Join(",", CsvFixedHeaders.Concat(keys.Select(k => k.Label)).Select(Q)));
        foreach (var r in rows)
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson) ?? new();
            var attempt = atts.FirstOrDefault(a => a.RegistrationId == r.Id);
            sb.AppendLine(string.Join(",", new[] { r.Name, r.Email, r.Status.ToString(), r.CreatedAt.ToString("u", CultureInfo.InvariantCulture), attempt?.Score.ToString(CultureInfo.InvariantCulture), attempt?.ExitCount.ToString(CultureInfo.InvariantCulture) }.Concat(keys.Select(k => d.GetValueOrDefault(k.Key))).Select(Q)));
        }
        return ServiceResult<FileContentDto>.Ok(new FileContentDto(Encoding.UTF8.GetBytes(sb.ToString()), $"registrations-{eventId}.csv"));
    }

    public async Task<ServiceResult<IdDto>> Resend(int id)
    {
        var r = await registrations.FindWithEventAsync(id);
        if (r is null) return ServiceResult<IdDto>.NotFound();
        if (r.Status != RegistrationStatus.Accepted) return ServiceResult<IdDto>.Conflict("Not accepted yet");
        r.Status = RegistrationStatus.Pending; // AcceptOne re-sends the email
        await AcceptOne(r);
        return ServiceResult<IdDto>.Ok(new IdDto(r.Id));
    }

    async Task AcceptOne(Registration r)
    {
        if (r.Status == RegistrationStatus.Accepted) return;
        var user = await users.FindByEmailAsync(r.Email);
        if (user is null)
        {
            user = new AppUser { Email = r.Email, Role = Role.User };
            await users.AddAsync(user);
        }
        string? rawToken = null;
        if (user.PasswordHash is null)
        {
            rawToken = TokenService.NewSetupToken();
            user.SetupToken = TokenService.HashToken(rawToken);
            user.SetupTokenExpiresAt = DateTime.UtcNow.AddDays(7);
        }
        await users.SaveChangesAsync();
        r.UserId = user.Id; r.Status = RegistrationStatus.Accepted; r.DecidedAt = DateTime.UtcNow;
        await registrations.SaveChangesAsync();

        var baseUrl = app.Value.FrontendUrl;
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
            log.LogWarning(ex, "Acceptance email to registration {RegistrationId} failed", r.Id);
            r.EmailError = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
        }
        await registrations.SaveChangesAsync();
    }
}
