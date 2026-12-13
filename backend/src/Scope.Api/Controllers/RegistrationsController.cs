using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Services;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Api.Controllers;

[ApiController]
public class RegistrationsController(RegistrationService registrations) : ApiControllerBase
{
    static RegisterSubmission Read(IFormCollection form) => new()
    {
        Values = form.Keys.ToDictionary(k => k, k => form[k].ToString()),
        Files = form.Files.Select(f => new SubmissionFile(f.Name, f.FileName, f.Length, () => f.OpenReadStream())).ToList(),
    };

    // Anyone can register with name + email. A logged-in user registers with their own account.
    [HttpPost("api/events/{eventId:int}/register"), AllowAnonymous, RequestSizeLimit(30_000_000), EnableRateLimiting("register")]
    public async Task<IActionResult> Register(int eventId, [FromForm] IFormCollection form) =>
        User.Identity?.IsAuthenticated == true && User.IsInRole("User")
            ? ToResult(await registrations.Register(eventId, User.UserId(), Read(form)))
            : ToResult(await registrations.RegisterPublic(eventId, Read(form)));

    [HttpGet("api/events/{eventId:int}/my-registration"), Authorize]
    public async Task<IActionResult> Mine(int eventId) => ToResult(await registrations.GetMine(eventId, User.UserId()));

    [HttpPut("api/events/{eventId:int}/register"), Authorize, RequestSizeLimit(30_000_000), EnableRateLimiting("register")]
    public async Task<IActionResult> UpdateMine(int eventId, [FromForm] IFormCollection form) =>
        ToResult(await registrations.UpdateMine(eventId, User.UserId(), Read(form)));

    [HttpPost("api/registrations/{id:int}/wait"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Wait(int id) => ToResult(await registrations.Wait(id));

    [HttpPost("api/events/{eventId:int}/send-info-all"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> InfoAll(int eventId, InfoDto dto) => ToResult(await registrations.SendInfoAll(eventId, dto));

    [HttpPost("api/registrations/{id:int}/info"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Info(int id, InfoDto dto) => ToResult(await registrations.SendInfo(id, dto));

    [HttpGet("api/events/{eventId:int}/registrations"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> List(int eventId, RegistrationStatus? status) => Ok(await registrations.List(eventId, status));

    [HttpPost("api/registrations/{id:int}/accept"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Accept(int id) => ToResult(await registrations.Accept(id));

    [HttpPost("api/registrations/{id:int}/reject"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reject(int id) => ToResult(await registrations.Reject(id));

    // Admin takes an acceptance back: Accepted -> Pending, the row and its data stay, no email is sent.
    [HttpPost("api/registrations/{id:int}/unaccept"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Unaccept(int id) => ToResult(await registrations.Unaccept(id));

    [HttpPost("api/events/{eventId:int}/unaccept-all"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> UnacceptAll(int eventId) => Ok(new { unaccepted = await registrations.UnacceptAll(eventId) });

    // Admin cleanup, e.g. a test registration.
    public record RestoreRow(string Name, string Email, Dictionary<string, string>? Data, int? PackageId, string? PaymentMethod, DateTime CreatedAt,
        string? TicketCode, string? InfoDate, string? InfoPlace, string? InfoMessage, string? PaymentStatus, string? PaymentReference, string? PaymentNote);

    // One-off admin restore of deleted registrations. Always Pending, never sends email.
    [HttpPost("api/events/{eventId:int}/restore-registrations"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Restore(int eventId, List<RestoreRow> rows, [FromServices] ScopeDb db)
    {
        var made = 0;
        foreach (var x in rows)
        {
            if (db.Registrations.Any(r => r.EventId == eventId && r.Email == x.Email)) continue;
            var ps = Enum.TryParse<PaymentStatus>(x.PaymentStatus, out var pv) ? pv : PaymentStatus.NotRequired;
            db.Registrations.Add(new Registration
            {
                EventId = eventId, Name = x.Name, Email = x.Email,
                DataJson = System.Text.Json.JsonSerializer.Serialize(x.Data ?? new()),
                PackageId = x.PackageId, PaymentMethod = x.PaymentMethod, Status = RegistrationStatus.Pending,
                CreatedAt = DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc), TicketCode = x.TicketCode,
                InfoDate = x.InfoDate, InfoPlace = x.InfoPlace, InfoMessage = x.InfoMessage,
                PaymentStatus = ps, PaymentReference = x.PaymentReference, PaymentNote = x.PaymentNote,
            });
            made++;
        }
        await db.SaveChangesAsync();
        return Ok(new { restored = made });
    }

    [HttpDelete("api/registrations/{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id, [FromServices] ScopeDb db)
    {
        var r = await db.Registrations.FindAsync(id);
        if (r is null) return NotFound();
        db.Registrations.Remove(r);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("api/events/{eventId:int}/accept-by-rule"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AcceptByRule(int eventId, AcceptRule rule) => ToResult(await registrations.AcceptByRule(eventId, rule));

    // Uploaded ID files are private: only an admin can download them.
    [HttpGet("api/registrations/{id:int}/files/{key}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> File(int id, string key)
    {
        var r = await registrations.GetFile(id, key);
        if (r.Status != ServiceStatus.Ok) return ToResult(r);
        Response.Headers["Content-Disposition"] = $"attachment; filename=\"{r.Value!.DownloadName}\"";
        return PhysicalFile(r.Value.Path, r.Value.ContentType);
    }

    [HttpGet("api/events/{eventId:int}/registrations.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Csv(int eventId)
    {
        var r = await registrations.Csv(eventId);
        if (r.Status != ServiceStatus.Ok) return ToResult(r);
        return File(r.Value!.Content, "text/csv", r.Value.DownloadName);
    }

    [HttpPost("api/registrations/{id:int}/resend"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Resend(int id) => ToResult(await registrations.Resend(id));

    // ---- Payment (InstaPay / mobile wallet) ----
    static PaymentSubmission ReadPayment(IFormCollection form) => new()
    {
        Method = form["paymentMethod"].ToString(),
        Reference = form["paymentReference"].ToString(),
        Proof = form.Files.FirstOrDefault(f => f.Name == "paymentProof") is { } f
            ? new SubmissionFile(f.Name, f.FileName, f.Length, () => f.OpenReadStream()) : null,
    };

    [HttpGet("api/events/{eventId:int}/my-payment"), Authorize]
    public async Task<IActionResult> MyPayment(int eventId) => ToResult(await registrations.MyPayment(eventId, User.UserId()));

    [HttpPost("api/events/{eventId:int}/my-payment"), Authorize, RequestSizeLimit(30_000_000), EnableRateLimiting("register")]
    public async Task<IActionResult> SubmitMyPayment(int eventId, [FromForm] IFormCollection form) =>
        ToResult(await registrations.SubmitMyPayment(eventId, User.UserId(), ReadPayment(form)));

    [HttpPost("api/registrations/{id:int}/payment/confirm"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ConfirmPayment(int id, PaymentNoteDto dto) => ToResult(await registrations.SetPaymentStatus(id, true, dto.Note));

    [HttpPost("api/registrations/{id:int}/payment/reject"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> RejectPayment(int id, PaymentNoteDto dto) => ToResult(await registrations.SetPaymentStatus(id, false, dto.Note));

    [HttpPost("api/registrations/{id:int}/payment/state"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PaymentState(int id, PaymentStateDto dto) => ToResult(await registrations.SetPaymentState(id, dto.State, dto.Note));

    [HttpPost("api/registrations/{id:int}/payment/link"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> NewPaymentLink(int id) => ToResult(await registrations.NewPaymentLink(id));

    [HttpGet("api/registrations/{id:int}/payment-proof"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> PaymentProof(int id)
    {
        var r = await registrations.PaymentProofFile(id);
        if (r.Status != ServiceStatus.Ok) return ToResult(r);
        Response.Headers["Content-Disposition"] = $"inline; filename=\"{r.Value!.DownloadName}\"";
        return PhysicalFile(r.Value.Path, r.Value.ContentType);
    }

    /// Printable name list for the door, for when a QR does not scan.
    [HttpGet("api/events/{eventId:int}/attendance.html"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Attendance(int eventId)
    {
        var r = await registrations.AttendanceHtml(eventId);
        if (r.Status != ServiceStatus.Ok) return ToResult(r);
        return File(r.Value!.Content, "text/html; charset=utf-8", r.Value.DownloadName);
    }
}
