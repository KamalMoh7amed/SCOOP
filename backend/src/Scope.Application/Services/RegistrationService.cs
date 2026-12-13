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
    ITicketRenderer tickets,
    ITicketSigner signer,
    IOptions<AppOptions> app,
    ILogger<RegistrationService> log)
{
    static readonly string[] AllowedExt = [".pdf", ".png", ".jpg", ".jpeg", ".webp"];
    static readonly string[] PaymentMethods = ["instapay", "wallet", "cash"];
    static readonly string[] CsvFixedHeaders = ["Name", "Email", "Status", "Created", "Payment status", "Payment amount", "Payment method", "Payment reference", "Quiz score", "Quiz exits"];
    const long MaxFile = 5 * 1024 * 1024;

    static bool LooksLike(string ext, byte[] h) => ext switch
    {
        ".pdf" => h.Length > 4 && h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46,
        ".png" => h.Length > 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".jpg" or ".jpeg" => h.Length > 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".webp" => h.Length > 12 && h[0] == 0x52 && h[1] == 0x49 && h[8] == 0x57 && h[9] == 0x45,
        _ => false,
    };

    /// How much this registration owes: the price of the chosen package, when the event takes payment.
    static (bool Required, decimal Amount) PaymentFor(Event ev, int? packageId)
    {
        var amount = packageId is int id ? ev.Packages.FirstOrDefault(p => p.Id == id)?.Price ?? 0 : 0;
        return (ev.PaymentEnabled && amount > 0, amount);
    }

    /// Validates and stores a payment screenshot / transfer receipt (same rules as other uploads).
    async Task<(string? Path, string? Error)> SaveProof(SubmissionFile? file)
    {
        if (file is null || file.Length == 0) return (null, null);
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExt.Contains(ext) || file.Length > MaxFile) return (null, "Payment proof: PDF or image up to 5MB only");
        var head = new byte[16];
        await using (var rs = file.Open()) { _ = await rs.ReadAsync(head); }
        if (!LooksLike(ext, head)) return (null, "Payment proof: file content does not match its type");
        await using var content = file.Open();
        return (await files.SaveAsync(content, ext), null);
    }

    /// Applies the payment part of a registration or of the payment link. Returns an error message or null.
    static Task<string?> ApplyPayment(Registration r, Event ev, int? packageId, PaymentSubmission pay) => Task.FromResult(ApplyPaymentCore(r, ev, packageId, pay));

    static string? ApplyPaymentCore(Registration r, Event ev, int? packageId, PaymentSubmission pay)
    {
        var (required, _) = PaymentFor(ev, packageId);
        if (!required)
        {
            r.PaymentStatus = PaymentStatus.NotRequired;
            return null;
        }
        // Money never moves through the site: the registrant only says how they plan to pay; the team follows up.
        var method = (pay.Method ?? "").Trim();
        if (method.Length == 0)
        {
            if (string.IsNullOrEmpty(r.PaymentMethod)) return "Choose how you plan to pay";
        }
        else
        {
            if (!PayMethods.Enabled(ev).Contains(method)) return "Choose one of the payment methods offered for this event";
            r.PaymentMethod = method;
        }
        if (r.PaymentStatus == PaymentStatus.NotRequired) r.PaymentStatus = PaymentStatus.Unpaid;
        return null;
    }

    static (string Raw, string Hash) NewPaymentToken()
    {
        var raw = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        return (raw, TokenService.HashToken(raw));
    }

    static PaymentViewDto View(Registration r, Event? ev = null)
    {
        ev ??= r.Event;
        var pkg = r.PackageId is int pid ? ev?.Packages.FirstOrDefault(p => p.Id == pid) : null;
        return new PaymentViewDto
        {
            EventName = ev?.Name ?? "", Name = r.Name, PackageName = pkg?.Name ?? "", PackageDescription = pkg?.Description ?? "", Amount = pkg?.Price ?? 0,
            Status = r.PaymentStatus.ToString(), Method = r.PaymentMethod, Reference = r.PaymentReference, Note = r.PaymentNote,
            HasProof = r.PaymentProofPath is not null, InstaPayEnabled = ev?.InstaPayEnabled ?? false, WalletEnabled = ev?.WalletEnabled ?? false,
            InstaPayHandle = ev?.InstaPayHandle, WalletNumber = ev?.WalletNumber,
            Instructions = ev?.PaymentInstructions, SubmittedAt = r.PaymentSubmittedAt, ConfirmedAt = r.PaymentConfirmedAt,
        };
    }

    /// Reads the payment fields of a registration form (paymentMethod, paymentReference, paymentProof).
    static PaymentSubmission ReadPayment(RegisterSubmission submission) => new()
    {
        Method = submission.Values.GetValueOrDefault("paymentMethod"),
        Reference = submission.Values.GetValueOrDefault("paymentReference"),
        Proof = submission.Files.FirstOrDefault(f => f.Key == "paymentProof"),
    };

    // Returns the validated answers, or an error message.
    async Task<(Dictionary<string, string>? data, int? packageId, string? error)> Collect(Event ev, RegisterSubmission submission, Dictionary<string, string>? previous)
    {
        string Get(string key) => submission.Values.TryGetValue(key, out var v) ? v : "";
        int? packageId = null;
        if (int.TryParse(Get("packageId"), out var pid))
        {
            if (!ev.Packages.Any(p => p.Id == pid)) return (null, null, "Unknown package");
            packageId = pid;
        }
        else if (ev.Packages.Count > 0) return (null, null, "Choose a package");

        var data = new Dictionary<string, string>();
        foreach (var f in ev.Fields.OrderBy(f => f.Order))
        {
            if (f.Type is "file" or "image")
            {
                var file = submission.Files.FirstOrDefault(x => x.Key == f.Key);
                if (file is null || file.Length == 0)
                {
                    if (previous is not null && previous.TryGetValue(f.Key, out var old)) { data[f.Key] = old; continue; }
                    if (f.Required) return (null, null, $"{f.Label} is required");
                    continue;
                }
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (!AllowedExt.Contains(ext) || file.Length > MaxFile)
                    return (null, null, $"{f.Label}: PDF or image up to 5MB only");
                var head = new byte[16];
                await using (var rs = file.Open()) { _ = await rs.ReadAsync(head); }
                if (!LooksLike(ext, head)) return (null, null, $"{f.Label}: file content does not match its type");
                await using var content = file.Open();
                data[f.Key] = await files.SaveAsync(content, ext);
            }
            else
            {
                var v = Get(f.Key).Trim();
                if (v.Length > (f.Type == "textarea" ? 2000 : 500)) return (null, null, $"{f.Label} is too long");
                if (f.Type == "phone" && v.Length > 0 && !Regex.IsMatch(v, @"^\+?[0-9 \-]{7,20}$")) return (null, null, $"{f.Label}: invalid phone number");
                if (f.Type == "number" && v.Length > 0 && !decimal.TryParse(v, CultureInfo.InvariantCulture, out _)) return (null, null, $"{f.Label}: must be a number");
                if (v.Length == 0 && f.Required) return (null, null, $"{f.Label} is required");
                var choices = (f.Options ?? "").Split(',').Select(o => o.Trim()).ToList();
                if (f.Type is "select" or "radio" && v.Length > 0 && !choices.Contains(v))
                    return (null, null, $"{f.Label}: invalid choice");
                if (f.Type == "checkbox" && v.Length > 0)
                {
                    var picked = v.Split(',').Select(o => o.Trim()).Where(o => o.Length > 0).Distinct().ToList();
                    if (picked.Any(o => !choices.Contains(o))) return (null, null, $"{f.Label}: invalid choice");
                    v = string.Join(", ", picked);
                }
                if (f.Type == "date" && v.Length > 0 && !DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    return (null, null, $"{f.Label}: invalid date");
                if (v.Length > 0) data[f.Key] = v;
            }
        }
        // Ticket photo: a built-in upload stored with the answers under the key "ticketPhoto".
        if (ev.TicketEnabled)
        {
            var photo = submission.Files.FirstOrDefault(x => x.Key == "ticketPhoto");
            if (photo is null || photo.Length == 0)
            {
                if (previous is not null && previous.TryGetValue("ticketPhoto", out var oldPhoto)) data["ticketPhoto"] = oldPhoto;
            }
            else
            {
                var pext = Path.GetExtension(photo.FileName).ToLowerInvariant();
                if (pext is not (".jpg" or ".jpeg" or ".png" or ".webp") || photo.Length > MaxFile) return (null, null, "Photo: JPG, PNG or WEBP up to 5MB only");
                var phead = new byte[16];
                await using (var prs = photo.Open()) { _ = await prs.ReadAsync(phead); }
                if (!LooksLike(pext, phead)) return (null, null, "Photo: file content does not match its type");
                await using var pcontent = photo.Open();
                data["ticketPhoto"] = await files.SaveAsync(pcontent, pext);
            }
        }
        return (data, packageId, null);
    }

    // Registration needs an account: name and email come from it, one registration per account per event.
    public async Task<ServiceResult<RegisterResultDto>> Register(int eventId, int userId, RegisterSubmission submission)
    {
        var ev = await events.FindAsync(eventId);
        if (ev is null) return ServiceResult<RegisterResultDto>.NotFound();
        if (!ev.IsOpen) return ServiceResult<RegisterResultDto>.BadRequest("Registration is closed");
        if (ev.RegistrationDeadline is not null && ev.RegistrationDeadline < DateTime.UtcNow)
            return ServiceResult<RegisterResultDto>.BadRequest("Registration deadline has passed");
        if (ev.Capacity is not null && await registrations.CountByEventAsync(eventId) >= ev.Capacity)
            return ServiceResult<RegisterResultDto>.BadRequest("This event is full");
        var user = await users.FindByIdAsync(userId);
        if (user is null) return ServiceResult<RegisterResultDto>.Unauthorized("Log in again");
        if (await registrations.FindByUserAsync(eventId, userId) is not null || await registrations.ExistsAsync(eventId, user.Email))
            return ServiceResult<RegisterResultDto>.Conflict("You already registered for this event. You can edit it from your account.");
        var (data, packageId, error) = await Collect(ev, submission, null);
        if (error is not null) return ServiceResult<RegisterResultDto>.BadRequest(error);
        var reg = new Registration
        {
            EventId = eventId, UserId = userId, Name = string.IsNullOrWhiteSpace(user.Name) ? user.Email.Split('@')[0] : user.Name, Email = user.Email,
            DataJson = JsonSerializer.Serialize(data), PackageId = packageId,
        };
        var payError = await ApplyPayment(reg, ev, packageId, ReadPayment(submission));
        if (payError is not null) return ServiceResult<RegisterResultDto>.BadRequest(payError);
        var (raw, hash) = NewPaymentToken();
        reg.PaymentTokenHash = hash;
        reg.TicketCode ??= await UniqueTicketCode();
        registrations.Add(reg);
        await registrations.SaveChangesAsync();
        return ServiceResult<RegisterResultDto>.Ok(new RegisterResultDto("Registered. Follow the status from your account.", raw, reg.PaymentStatus.ToString(), PaymentFor(ev, packageId).Amount, ev.TicketEnabled ? reg.TicketCode : null));
    }

    /// Public registration: no account needed. The account is created when the admin accepts (email locked to this address).
    public async Task<ServiceResult<RegisterResultDto>> RegisterPublic(int eventId, RegisterSubmission submission)
    {
        var ev = await events.FindAsync(eventId);
        if (ev is null) return ServiceResult<RegisterResultDto>.NotFound();
        if (!ev.IsOpen) return ServiceResult<RegisterResultDto>.BadRequest("Registration is closed");
        if (ev.RegistrationDeadline is not null && ev.RegistrationDeadline < DateTime.UtcNow)
            return ServiceResult<RegisterResultDto>.BadRequest("Registration deadline has passed");
        if (ev.Capacity is not null && await registrations.CountByEventAsync(eventId) >= ev.Capacity)
            return ServiceResult<RegisterResultDto>.BadRequest("This event is full");
        var name = submission.Values.GetValueOrDefault("name")?.Trim() ?? "";
        var mail = submission.Values.GetValueOrDefault("email")?.Trim().ToLowerInvariant() ?? "";
        if (name.Length is 0 or > 120 || !System.Net.Mail.MailAddress.TryCreate(mail, out var parsed) || parsed.Address != mail || mail.Length > 200)
            return ServiceResult<RegisterResultDto>.BadRequest("Name and a valid email are required");
        if (await registrations.ExistsAsync(eventId, mail))
            return ServiceResult<RegisterResultDto>.Conflict("This email already registered for this event. Check your inbox for the status.");
        var (data, packageId, error) = await Collect(ev, submission, null);
        if (error is not null) return ServiceResult<RegisterResultDto>.BadRequest(error);
        var reg = new Registration
        {
            EventId = eventId, Name = name, Email = mail,
            DataJson = JsonSerializer.Serialize(data), PackageId = packageId,
        };
        var payError = await ApplyPayment(reg, ev, packageId, ReadPayment(submission));
        if (payError is not null) return ServiceResult<RegisterResultDto>.BadRequest(payError);
        var (raw, hash) = NewPaymentToken();
        reg.PaymentTokenHash = hash;
        reg.TicketCode ??= await UniqueTicketCode();
        registrations.Add(reg);
        await registrations.SaveChangesAsync();
        return ServiceResult<RegisterResultDto>.Ok(new RegisterResultDto("Registered. We will email you when the admin decides.", raw, reg.PaymentStatus.ToString(), PaymentFor(ev, packageId).Amount, ev.TicketEnabled ? reg.TicketCode : null));
    }

    /// Sends a fresh 7-day single-use link to finish the account. Always answers the same.
    public async Task<ServiceResult<MessageDto>> ResendSetupLink(string? emailAddress)
    {
        var mail = (emailAddress ?? "").Trim().ToLowerInvariant();
        var user = await users.FindByEmailAsync(mail);
        if (user is not null && user.Role == Role.User && user.PasswordHash is null)
        {
            var accepted = (await registrations.ListByUserAsync(user.Id)).FirstOrDefault(x => x.Status == RegistrationStatus.Accepted);
            if (accepted is not null)
            {
                var raw = TokenService.NewSetupToken();
                user.SetupToken = TokenService.HashToken(raw);
                user.SetupTokenExpiresAt = DateTime.UtcNow.AddDays(7);
                await users.SaveChangesAsync();
                await SendBatch([(accepted, raw)]);
            }
        }
        return ServiceResult<MessageDto>.Ok(new MessageDto("If this email has an accepted registration, a new link was sent."));
    }

    public async Task<ServiceResult<MyRegistrationDto>> GetMine(int eventId, int userId)
    {
        var r = await registrations.FindByUserAsync(eventId, userId);
        if (r is null) return ServiceResult<MyRegistrationDto>.NotFound();
        var amount = r.PackageId is int pid ? (await events.FindReadOnlyAsync(eventId))?.Packages.FirstOrDefault(p => p.Id == pid)?.Price ?? 0 : 0;
        return ServiceResult<MyRegistrationDto>.Ok(new MyRegistrationDto(r.Status.ToString(), r.PackageId, r.PaymentMethod,
            r.PaymentStatus.ToString(), r.PaymentReference, r.PaymentProofPath is not null, amount,
            JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson) ?? new()));
    }

    public async Task<ServiceResult<MessageDto>> UpdateMine(int eventId, int userId, RegisterSubmission submission)
    {
        var r = await registrations.FindByUserAsync(eventId, userId);
        if (r is null) return ServiceResult<MessageDto>.NotFound();
        if (r.Status == RegistrationStatus.Rejected) return ServiceResult<MessageDto>.Conflict("This registration was rejected and can't be edited");
        var ev = await events.FindAsync(eventId);
        if (ev is null) return ServiceResult<MessageDto>.NotFound();
        var (data, packageId, error) = await Collect(ev, submission, JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson));
        if (error is not null) return ServiceResult<MessageDto>.BadRequest(error);
        r.DataJson = JsonSerializer.Serialize(data); r.PackageId = packageId;
        var payError = await ApplyPayment(r, ev, packageId, ReadPayment(submission));
        if (payError is not null) return ServiceResult<MessageDto>.BadRequest(payError);
        await registrations.SaveChangesAsync();
        return ServiceResult<MessageDto>.Ok(new MessageDto("Registration updated."));
    }

    public async Task<List<RegistrationRowDto>> List(int eventId, RegistrationStatus? status)
    {
        var rows = await registrations.ListByEventAsync(eventId, status);
        var attempts = await quizzes.ListAttemptsByEventAsync(eventId);
        var ev = await events.FindReadOnlyAsync(eventId);
        return rows.Select(r =>
        {
            var a = attempts.FirstOrDefault(x => x.RegistrationId == r.Id);
            return new RegistrationRowDto
            {
                Id = r.Id, Name = r.Name, Email = r.Email, Status = r.Status.ToString(), CreatedAt = r.CreatedAt,
                PackageId = r.PackageId, PaymentMethod = r.PaymentMethod, EmailSent = r.EmailSentAt != null, EmailError = r.EmailError,
                InfoDate = r.InfoDate, InfoPlace = r.InfoPlace, InfoMessage = r.InfoMessage, TicketCode = r.TicketCode,
                PaymentStatus = r.PaymentStatus.ToString(),
                PaymentAmount = r.PackageId is int pid ? ev?.Packages.FirstOrDefault(p => p.Id == pid)?.Price ?? 0 : 0,
                PaymentReference = r.PaymentReference, HasPaymentProof = r.PaymentProofPath is not null,
                PaymentNote = r.PaymentNote, PaymentConfirmedAt = r.PaymentConfirmedAt,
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

    // Admin takes an acceptance back: the row goes to Pending and nothing else changes. No email.
    public async Task<ServiceResult<AcceptResultDto>> Unaccept(int id)
    {
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.Status != RegistrationStatus.Accepted) return ServiceResult<AcceptResultDto>.Conflict("Not accepted");
        r.Status = RegistrationStatus.Pending; r.DecidedAt = null;
        await registrations.SaveChangesAsync();
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString() });
    }

    // Bulk twin: every accepted registration on the event goes back to Pending. No email, nothing deleted.
    public async Task<int> UnacceptAll(int eventId)
    {
        var list = await registrations.ListAcceptedTrackedAsync(eventId);
        foreach (var r in list) { r.Status = RegistrationStatus.Pending; r.DecidedAt = null; }
        if (list.Count > 0) await registrations.SaveChangesAsync();
        return list.Count;
    }

    public async Task<ServiceResult<AcceptResultDto>> Wait(int id)
    {
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.Status == RegistrationStatus.Accepted) return ServiceResult<AcceptResultDto>.Conflict("Already accepted");
        r.Status = RegistrationStatus.Waiting; r.DecidedAt = DateTime.UtcNow;
        await registrations.SaveChangesAsync();
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString() });
    }

    // Admin sends an attendee the date, place and ticket as a full email; it is also kept for their account page.
    public async Task<ServiceResult<AcceptResultDto>> SendInfo(int id, InfoDto dto)
    {
        var r = await registrations.FindWithEventAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.Status != RegistrationStatus.Accepted) return ServiceResult<AcceptResultDto>.Conflict("Accept the registration first");
        if (string.IsNullOrWhiteSpace(dto.Date) && string.IsNullOrWhiteSpace(dto.Place) && string.IsNullOrWhiteSpace(dto.Message))
            return ServiceResult<AcceptResultDto>.BadRequest("Write a date, a place or a message");
        string Clip(string? v, int n) { v = (v ?? "").Trim(); return v.Length > n ? v[..n] : v; }
        r.InfoDate = Clip(dto.Date, 200); r.InfoPlace = Clip(dto.Place, 300); r.InfoMessage = Clip(dto.Message, 2000);
        r.TicketCode ??= await UniqueTicketCode();
        await registrations.SaveChangesAsync();
        await SendAcceptanceEmail(r, null);
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString(), EmailSent = r.EmailSentAt != null, EmailError = r.EmailError });
    }

    // Same details to every accepted attendee of the event, emailed and shown in their accounts.
    public async Task<ServiceResult<SendAllResultDto>> SendInfoAll(int eventId, InfoDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Date) && string.IsNullOrWhiteSpace(dto.Place) && string.IsNullOrWhiteSpace(dto.Message))
            return ServiceResult<SendAllResultDto>.BadRequest("Write a date, a place or a message");
        var list = await registrations.ListAcceptedTrackedAsync(eventId);
        string Clip(string? v, int n) { v = (v ?? "").Trim(); return v.Length > n ? v[..n] : v; }
        foreach (var r in list)
        {
            r.InfoDate = Clip(dto.Date, 200); r.InfoPlace = Clip(dto.Place, 300); r.InfoMessage = Clip(dto.Message, 2000);
            r.TicketCode ??= await UniqueTicketCode();
        }
        await registrations.SaveChangesAsync();
        await SendBatch(list.Select(r => (r, (string?)null)).ToList());
        return ServiceResult<SendAllResultDto>.Ok(new SendAllResultDto(list.Count, list.Count(r => r.EmailError is null), list.Count(r => r.EmailError is not null)));
    }

    static string NewTicketCode() =>
        Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6));

    async Task<string> UniqueTicketCode()
    {
        string c;
        do { c = NewTicketCode(); } while (await registrations.TicketCodeExistsAsync(c));
        return c;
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
        var toSend = new List<(Registration, string?)>();
        foreach (var r in list) { var t = await AcceptDb(r); if (r.Status == RegistrationStatus.Accepted) toSend.Add((r, t)); }
        await SendBatch(toSend);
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
            var amount = r.PackageId is int pid ? ev.Packages.FirstOrDefault(p => p.Id == pid)?.Price ?? 0 : 0;
            sb.AppendLine(string.Join(",", new[]
            {
                r.Name, r.Email, r.Status.ToString(), r.CreatedAt.ToString("u", CultureInfo.InvariantCulture),
                r.PaymentStatus.ToString(), amount.ToString("0.##", CultureInfo.InvariantCulture), r.PaymentMethod, r.PaymentReference,
                attempt?.Score.ToString(CultureInfo.InvariantCulture), attempt?.ExitCount.ToString(CultureInfo.InvariantCulture),
            }.Concat(keys.Select(k => d.GetValueOrDefault(k.Key))).Select(Q)));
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
        var tok = await AcceptDb(r);
        await SendBatch([(r, tok)]);
    }

    /// Accepts in the database only (no email); returns the set-password token when the account has no password yet.
    async Task<string?> AcceptDb(Registration r)
    {
        if (r.Status == RegistrationStatus.Accepted) return null;
        var user = r.UserId is int uid ? await users.FindByIdAsync(uid) : await users.FindByEmailAsync(r.Email);
        if (user is null)
        {
            user = new AppUser { Name = r.Name, Email = r.Email, Role = Role.User };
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
        r.TicketCode ??= await UniqueTicketCode();
        await registrations.SaveChangesAsync();
        return rawToken;
    }

    /// Day-before reminder: one email per accepted attendee, with QR, date and place. Marks each as sent.
    public async Task<int> SendDueReminders()
    {
        var due = await registrations.ListDueRemindersAsync(DateTime.UtcNow);
        var sent = 0;
        foreach (var r in due)
        {
            try
            {
                var (to, subject, body) = BuildReminder(r);
                await email.SendAsync(to, subject, body);
                r.ReminderSentAt = DateTime.UtcNow; sent++;
            }
            catch (Exception ex) { log.LogWarning(ex, "Reminder to registration {RegistrationId} failed", r.Id); }
            await registrations.SaveChangesAsync();
        }
        return sent;
    }

    (string to, string subject, string body) BuildReminder(Registration r)
    {
        var baseUrl = app.Value.FrontendUrl; var apiUrl = app.Value.ApiUrl;
        Func<string, string> enc = System.Net.WebUtility.HtmlEncode!;
        TimeZoneInfo tz; try { tz = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); } catch { tz = TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
        var when = TimeZoneInfo.ConvertTimeFromUtc(r.Event!.StartsAt!.Value, tz).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var place = r.InfoPlace ?? r.Event.Place;
        string Row(string k, string? v) => string.IsNullOrWhiteSpace(v) ? "" : $"<tr><td style=\"padding:6px 12px;color:#6b7280\">{k}</td><td style=\"padding:6px 12px;font-weight:600\">{enc(v)}</td></tr>";
        var qr = string.IsNullOrEmpty(apiUrl) || r.TicketCode is null ? "" : $"<p><img src=\"{apiUrl}/api/tickets/{r.TicketCode}.png\" width=\"180\" height=\"180\" alt=\"QR\" /><br/><b>{r.TicketCode}</b></p>";
        var body = $"<div dir=\"rtl\" style=\"font-family:Cairo,Arial,sans-serif;color:#142238;max-width:520px;text-align:right\">" +
                   $"<div style=\"border-bottom:3px solid #c3972a;padding-bottom:10px;margin-bottom:14px\"><img src=\"{baseUrl}/logo.png\" height=\"56\" alt=\"AAPG Suez Chapter\" /></div>" +
                   $"<p>تذكير: فعالية <b>{enc(r.Event.Name)}</b> بكرة. خد معاك تذكرة الـ QR دي.</p>" +
                   $"<table style=\"border-collapse:collapse;margin:12px 0\">{Row("التاريخ / الوقت", when)}{Row("المكان / القاعة", place)}{Row("ملاحظة", r.InfoMessage)}</table>{qr}" +
                   $"<p><a style=\"background:#0d3960;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none\" href=\"{baseUrl}/account\">فتح حسابي</a></p></div>";
        return (r.Email, $"تذكير: {r.Event.Name} بكرة", body);
    }

    async Task SendAcceptanceEmail(Registration r, string? rawToken) => await SendBatch([(r, rawToken)]);

    /// Sends several emails a few at a time (so 150 people do not take minutes), then records every result with one save.
    async Task SendBatch(List<(Registration r, string? token)> items)
    {
        var results = new System.Collections.Concurrent.ConcurrentDictionary<int, string?>();
        await Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (it, _) =>
        {
            var (to, subject, body, inline) = BuildEmail(it.r, it.token);
            try { await email.SendAsync(to, subject, body, inline is null ? null : [inline]); results[it.r.Id] = null; }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Email to registration {RegistrationId} failed", it.r.Id);
                results[it.r.Id] = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
            }
        });
        foreach (var (r, _) in items)
        {
            if (!results.TryGetValue(r.Id, out var err)) continue;
            if (err is null) { r.EmailSentAt = DateTime.UtcNow; r.EmailError = null; } else r.EmailError = err;
        }
        await registrations.SaveChangesAsync();
    }


    // ---- Payment (InstaPay / mobile wallet) ----

    /// The registrant's own payment page, reached from the link they got after registering.
    public async Task<ServiceResult<PaymentViewDto>> PaymentView(string? token)
    {
        var r = await registrations.FindByPaymentTokenAsync(TokenService.HashToken((token ?? "").Trim()));
        return r is null ? ServiceResult<PaymentViewDto>.NotFound() : ServiceResult<PaymentViewDto>.Ok(View(r));
    }

    public async Task<ServiceResult<PaymentViewDto>> SubmitPayment(string? token, PaymentSubmission pay)
    {
        var r = await registrations.FindByPaymentTokenAsync(TokenService.HashToken((token ?? "").Trim()));
        if (r is null || r.Event is null) return ServiceResult<PaymentViewDto>.NotFound();
        if (r.Status == RegistrationStatus.Rejected) return ServiceResult<PaymentViewDto>.Conflict("This registration was rejected");
        if (r.PaymentStatus == PaymentStatus.Confirmed) return ServiceResult<PaymentViewDto>.Ok(View(r));
        var error = await ApplyPayment(r, r.Event, r.PackageId, pay);
        if (error is not null) return ServiceResult<PaymentViewDto>.BadRequest(error);
        await registrations.SaveChangesAsync();
        return ServiceResult<PaymentViewDto>.Ok(View(r));
    }

    /// Same thing for a logged-in attendee, from their account page.
    public async Task<ServiceResult<PaymentViewDto>> MyPayment(int eventId, int userId)
    {
        var r = await registrations.FindByUserAsync(eventId, userId);
        if (r is null) return ServiceResult<PaymentViewDto>.NotFound();
        var ev = await events.FindReadOnlyAsync(eventId);
        if (ev is not null) r.Event = ev;
        return ServiceResult<PaymentViewDto>.Ok(View(r));
    }

    public async Task<ServiceResult<PaymentViewDto>> SubmitMyPayment(int eventId, int userId, PaymentSubmission pay)
    {
        var r = await registrations.FindByUserAsync(eventId, userId);
        if (r is null) return ServiceResult<PaymentViewDto>.NotFound();
        var ev = await events.FindReadOnlyAsync(eventId);
        if (ev is null) return ServiceResult<PaymentViewDto>.NotFound();
        if (r.Status == RegistrationStatus.Rejected) return ServiceResult<PaymentViewDto>.Conflict("This registration was rejected");
        if (r.PaymentStatus == PaymentStatus.Confirmed) return ServiceResult<PaymentViewDto>.Ok(View(r, ev));
        var error = await ApplyPayment(r, ev, r.PackageId, pay);
        if (error is not null) return ServiceResult<PaymentViewDto>.BadRequest(error);
        await registrations.SaveChangesAsync();
        return ServiceResult<PaymentViewDto>.Ok(View(r, ev));
    }

    /// Admin marks a payment as received (or sends it back for a new receipt).
    /// The team records the outcome after contacting the attendee: Unpaid, Confirmed (paid) or CashAtDoor.
    public async Task<ServiceResult<AcceptResultDto>> SetPaymentState(int id, string state, string? note)
    {
        if (!Enum.TryParse<PaymentStatus>(state, out var st) || st is not (PaymentStatus.Unpaid or PaymentStatus.Confirmed or PaymentStatus.CashAtDoor))
            return ServiceResult<AcceptResultDto>.BadRequest("State must be Unpaid, Confirmed or CashAtDoor");
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.PaymentStatus == PaymentStatus.NotRequired && r.PaymentMethod is null) return ServiceResult<AcceptResultDto>.BadRequest("This registration needs no payment");
        r.PaymentStatus = st;
        r.PaymentConfirmedAt = st == PaymentStatus.Confirmed ? DateTime.UtcNow : null;
        var trimmed = (note ?? "").Trim();
        r.PaymentNote = trimmed.Length == 0 ? null : trimmed.Length > 300 ? trimmed[..300] : trimmed;
        await registrations.SaveChangesAsync();
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString() });
    }

    public async Task<ServiceResult<AcceptResultDto>> SetPaymentStatus(int id, bool confirmed, string? note)
    {
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<AcceptResultDto>.NotFound();
        if (r.PaymentStatus == PaymentStatus.NotRequired) return ServiceResult<AcceptResultDto>.BadRequest("This registration needs no payment");
        r.PaymentStatus = confirmed ? PaymentStatus.Confirmed : PaymentStatus.Rejected;
        r.PaymentConfirmedAt = confirmed ? DateTime.UtcNow : null;
        var trimmed = (note ?? "").Trim();
        r.PaymentNote = trimmed.Length == 0 ? null : trimmed.Length > 300 ? trimmed[..300] : trimmed;
        await registrations.SaveChangesAsync();
        return ServiceResult<AcceptResultDto>.Ok(new AcceptResultDto { Id = r.Id, Status = r.Status.ToString() });
    }

    /// A fresh payment link the admin can send when the registrant lost theirs. Returns the raw token.
    public async Task<ServiceResult<PaymentLinkDto>> NewPaymentLink(int id)
    {
        var r = await registrations.FindAsync(id);
        if (r is null) return ServiceResult<PaymentLinkDto>.NotFound();
        var (raw, hash) = NewPaymentToken();
        r.PaymentTokenHash = hash;
        await registrations.SaveChangesAsync();
        return ServiceResult<PaymentLinkDto>.Ok(new PaymentLinkDto(r.Id, raw));
    }

    public async Task<ServiceResult<StoredFileDto>> PaymentProofFile(int id)
    {
        var r = await registrations.FindReadOnlyAsync(id);
        if (r?.PaymentProofPath is null) return ServiceResult<StoredFileDto>.NotFound();
        var path = files.GetFullPath(r.PaymentProofPath);
        if (path is null) return ServiceResult<StoredFileDto>.NotFound();
        var type = Path.GetExtension(r.PaymentProofPath).ToLowerInvariant() switch
        { ".pdf" => "application/pdf", ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        return ServiceResult<StoredFileDto>.Ok(new StoredFileDto(path, type, r.PaymentProofPath));
    }

    /// Printable name list for the door: everyone accepted, with the details a volunteer needs when a QR fails.
    public async Task<ServiceResult<FileContentDto>> AttendanceHtml(int eventId)
    {
        var ev = await events.FindReadOnlyAsync(eventId);
        if (ev is null) return ServiceResult<FileContentDto>.NotFound();
        var rows = await registrations.ListByEventAsync(eventId, RegistrationStatus.Accepted);
        var phoneKeys = ev.Fields.Where(f => f.Type is "phone" or "text").OrderBy(f => f.Order).ToList();
        Func<string, string> enc = System.Net.WebUtility.HtmlEncode!;
        string Phone(Registration r)
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(r.DataJson) ?? new();
            foreach (var f in phoneKeys)
                if (f.Label.Contains("phone", StringComparison.OrdinalIgnoreCase) || f.Label.Contains("whatsapp", StringComparison.OrdinalIgnoreCase)
                    || f.Label.Contains("موبايل") || f.Label.Contains("هاتف"))
                    if (d.TryGetValue(f.Key, out var v) && v.Length > 0) return v;
            return "";
        }
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"ar\" dir=\"rtl\"><head><meta charset=\"utf-8\"><title>");
        sb.Append(enc("قائمة الحضور - " + ev.Name)).Append("</title><style>");
        sb.Append("body{font-family:Cairo,'Segoe UI',Tahoma,sans-serif;margin:24px;color:#142238}");
        sb.Append("h1{color:#0d3960;margin:0 0 4px;font-size:22px} .sub{color:#666;margin-bottom:14px;font-size:13px}");
        sb.Append("table{border-collapse:collapse;width:100%;font-size:13px} th,td{border:1px solid #cfd6de;padding:7px 9px;text-align:right}");
        sb.Append("th{background:#0d3960;color:#fff} tr:nth-child(even) td{background:#f7f9fb}");
        sb.Append(".box{width:26px;height:26px;border:1.5px solid #0d3960;border-radius:4px;display:inline-block}");
        sb.Append("input{padding:8px;width:320px;margin-bottom:12px;border:1px solid #cfd6de;border-radius:6px;font:inherit}");
        sb.Append("@media print{input{display:none}body{margin:8px}}");
        sb.Append("</style></head><body>");
        sb.Append("<h1>").Append(enc("قائمة الحضور — " + ev.Name)).Append("</h1>");
        sb.Append("<div class=\"sub\">").Append(enc($"المقبولون: {rows.Count} · {(ev.StartsAt is null ? "" : "التاريخ: " + ev.StartsAt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " · ")}{ev.Place ?? ""}")).Append("</div>");
        sb.Append("<input placeholder=\"").Append(enc("ابحث بالاسم أو الإيميل")).Append("\" oninput=\"var q=this.value.toLowerCase();document.querySelectorAll('tbody tr').forEach(function(r){r.style.display=r.innerText.toLowerCase().indexOf(q)<0?'none':''})\">");
        sb.Append("<table><thead><tr><th style=\"width:40px\">#</th><th>").Append(enc("الاسم")).Append("</th><th>").Append(enc("الإيميل")).Append("</th><th>")
          .Append(enc("الموبايل")).Append("</th><th>").Append(enc("التذكرة")).Append("</th><th>").Append(enc("الدفع")).Append("</th><th style=\"width:60px\">").Append(enc("حضر")).Append("</th></tr></thead><tbody>");
        var i = 0;
        foreach (var r in rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
        {
            i++;
            var pay = r.PaymentStatus switch
            {
                PaymentStatus.Confirmed => "مدفوع",
                PaymentStatus.Submitted => "بانتظار التأكيد",
                PaymentStatus.Unpaid => "لم يدفع",
                PaymentStatus.Rejected => "مرفوض",
                _ => "—",
            };
            sb.Append("<tr><td>").Append(i).Append("</td><td><b>").Append(enc(r.Name)).Append("</b></td><td dir=\"ltr\">").Append(enc(r.Email))
              .Append("</td><td dir=\"ltr\">").Append(enc(Phone(r))).Append("</td><td dir=\"ltr\">").Append(enc(r.TicketCode ?? "")).Append("</td><td>")
              .Append(enc(pay)).Append("</td><td><span class=\"box\"></span></td></tr>");
        }
        sb.Append("</tbody></table></body></html>");
        return ServiceResult<FileContentDto>.Ok(new FileContentDto(Encoding.UTF8.GetBytes(sb.ToString()), $"attendance-{eventId}.html"));
    }

    /// The acceptance email: the admin's title and description, the ticket with the name, the ticket number
    /// and the QR printed on it, then the two buttons (account, download) and a short note.
    /// Built with tables and inline styles so Gmail and Outlook keep the layout.
    (string to, string subject, string body, InlineImage? inline) BuildEmail(Registration r, string? rawToken)
    {
        var baseUrl = app.Value.FrontendUrl;
        var apiUrl = app.Value.ApiUrl;
        Func<string, string> enc = System.Net.WebUtility.HtmlEncode!;
        const string font = "'Segoe UI',Tahoma,Arial,sans-serif";
        var logo = string.IsNullOrWhiteSpace(r.Event?.LogoUrl) ? $"{baseUrl}/scope-logo.png" : r.Event!.LogoUrl!;
        var title = enc(r.Event?.Name ?? "");
        var text = enc(r.Event?.AcceptanceBody ?? "").Replace("\n", "<br/>");
        var code = r.TicketCode ?? "";
        var ticketUrl = string.IsNullOrEmpty(apiUrl) || code.Length == 0 ? "" : $"{apiUrl}/api/tickets/{code}/ticket.jpg";
        var downloadUrl = string.IsNullOrEmpty(apiUrl) || code.Length == 0 ? "" : $"{apiUrl}/api/tickets/{code}/download";
        InlineImage? inline = null;
        var ticket = "";
        if (code.Length > 0)
        {
            var alt = enc($"تذكرة {r.Name} — رقم {code}");
            try
            {
                var jpg = tickets.RenderTicket(r.Name, code, signer.Payload(code));
                inline = new InlineImage("scope-ticket", $"ticket-{code}.jpg", jpg, "image/jpeg");
                ticket = $"<img src=\"cid:scope-ticket\" width=\"480\" alt=\"{alt}\" style=\"display:block;width:100%;max-width:480px;height:auto;border:0;border-radius:10px\" />";
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Ticket image for registration {RegistrationId} could not be drawn", r.Id);
                if (ticketUrl.Length > 0) ticket = $"<img src=\"{ticketUrl}\" width=\"480\" alt=\"{alt}\" style=\"display:block;width:100%;max-width:480px;height:auto;border:0;border-radius:10px\" />";
            }
        }
        var ticketBlock = ticket.Length == 0 ? "" :
            $"<tr><td align=\"center\" style=\"padding:24px 24px 0\">" +
            (ticketUrl.Length == 0 ? ticket : $"<a href=\"{ticketUrl}\" style=\"text-decoration:none\">{ticket}</a>") +
            "</td></tr>";

        var accountLink = rawToken is null ? $"{baseUrl}/account" : $"{baseUrl}/set-password?token={rawToken}";
        var accountLabel = rawToken is null ? "فتح حسابي" : "كمّل حسابك";
        var buttons =
            "<tr><td align=\"center\" style=\"padding:26px 24px 0\"><table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" width=\"100%\" style=\"width:100%;max-width:320px\">" +
            $"<tr><td align=\"center\" style=\"border:1px solid #d1d5db;border-radius:10px;padding:14px 20px;background:#ffffff\"><a href=\"{(downloadUrl.Length == 0 ? accountLink : downloadUrl)}\" style=\"font-family:{font};color:#1f2937;font-size:16px;font-weight:600;text-decoration:none;display:block\">حمّل التيكت</a></td></tr>" +
            "<tr><td style=\"height:10px;line-height:10px;font-size:0\">&nbsp;</td></tr>" +
            $"<tr><td align=\"center\" bgcolor=\"#0d3960\" style=\"background:#0d3960;border-radius:10px;padding:14px 20px\"><a href=\"{accountLink}\" style=\"font-family:{font};color:#ffffff;font-size:16px;font-weight:700;text-decoration:none;display:block\">{accountLabel}</a></td></tr>" +
            "</table></td></tr>";

        var note = rawToken is null ? "" :
            "<tr><td align=\"center\" style=\"padding:16px 32px 0\"><p style=\"margin:0;font-family:" + font + ";font-size:13px;line-height:1.6;color:#6b7280;text-align:center\">" +
            $"الحساب مرتبط بالبريد: <b dir=\"ltr\">{enc(r.Email)}</b> · الرابط صالح 7 أيام ويعمل مرة واحدة.</p></td></tr>";

        var body =
            $"<div dir=\"rtl\" style=\"background:#f4f6f8;padding:24px 12px;font-family:{font}\">" +
            "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background:#f4f6f8\"><tr><td align=\"center\">" +
            "<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width:100%;max-width:600px;background:#ffffff;border:1px solid #e5e7eb;border-radius:12px\">" +
            "<tr><td align=\"center\" style=\"padding:28px 24px 0\">" +
            $"<img src=\"{enc(logo)}\" width=\"150\" alt=\"SCOPE\" style=\"display:block;border:0;width:150px;max-width:150px;height:auto\" /></td></tr>" +
            "<tr><td style=\"padding:18px 40px 0\"><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td style=\"height:2px;line-height:2px;font-size:0;background:#c3972a\">&nbsp;</td></tr></table></td></tr>" +
            "<tr><td style=\"padding:24px 32px 0\">" +
            (title.Length == 0 ? "" : $"<h1 style=\"margin:0 0 12px;font-family:{font};font-size:22px;line-height:1.4;font-weight:700;color:#0d3960;text-align:right\">{title}</h1>") +
            (text.Length == 0 ? "" : $"<p style=\"margin:0;font-family:{font};font-size:16px;line-height:1.7;color:#1f2937;text-align:right\">{text}</p>") +
            "</td></tr>" +
            ticketBlock + buttons + note +
            "<tr><td align=\"center\" style=\"padding:24px 24px 26px\"><p style=\"margin:0;font-family:" + font + ";font-size:12px;line-height:1.6;color:#9ca3af;text-align:center\">AAPG Suez Chapter — SCOPE</p></td></tr>" +
            "</table></td></tr></table></div>";

        return (r.Email, r.Event?.AcceptanceSubject ?? "Accepted", body, inline);
    }
}
