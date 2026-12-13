using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Api.Controllers;

[ApiController]
public class TicketsController : ControllerBase
{
    // The code is a random 12-char token, so the ticket is only reachable by whoever got it.
    [HttpGet("api/tickets/{code}.png")]
    public async Task<IActionResult> Qr(string code, [FromServices] ScopeDb db, [FromServices] ITicketSigner signer)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.Include(r => r.Event).FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null) return NotFound();
        // The QR carries the ticket code and its HMAC signature, so a made-up code cannot pass the gate.
        var payload = signer.Payload(code);
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(10, new byte[] { 13, 57, 96, 255 }, new byte[] { 255, 255, 255, 255 });
        Response.Headers.CacheControl = "public, max-age=86400";
        return File(png, "image/png");
    }

    // The finished ticket: the artwork with the name, the QR and the ticket number printed on it.
    [HttpGet("api/tickets/{code}/ticket.jpg")]
    public async Task<IActionResult> CardPng(string code, [FromServices] ScopeDb db, [FromServices] ITicketRenderer tickets, [FromServices] ITicketSigner signer)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null) return NotFound();
        var png = tickets.RenderTicket(reg.Name, code, signer.Payload(code));
        Response.Headers.CacheControl = "public, max-age=300";
        // opens in the browser (so it can be saved) and carries a readable file name
        Response.Headers.ContentDisposition = $"inline; filename=\"ticket-{code}.jpg\"";
        return File(png, "image/jpeg");
    }

    // Same ticket, but answered as a download so phones save it instead of opening a viewer.
    [HttpGet("api/tickets/{code}/download")]
    public async Task<IActionResult> Download(string code, [FromServices] ScopeDb db, [FromServices] ITicketRenderer tickets, [FromServices] ITicketSigner signer)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null) return NotFound();
        var png = tickets.RenderTicket(reg.Name, code, signer.Payload(code));
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ContentDisposition = $"attachment; filename=\"ticket-{code}.jpg\"";
        return File(png, "image/jpeg");
    }

    // Door staff can scan or open this to verify a ticket without logging in.
    [HttpGet("api/tickets/{code}")]
    public async Task<IActionResult> Verify(string code, [FromServices] ScopeDb db)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.Include(r => r.Event).FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg is null) return NotFound();
        return Ok(new { code, name = reg.Name, email = reg.Email, @event = reg.Event?.Name, status = reg.Status.ToString() });
    }

    static string MimeFor(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };

    // Everything the ticket card needs. Reachable only with the random ticket code.
    [HttpGet("api/tickets/{code}/card")]
    public async Task<IActionResult> Card(string code, [FromServices] ScopeDb db)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.Include(r => r.Event).FirstOrDefaultAsync(r => r.TicketCode == code);
        if (reg?.Event is null || reg.Status == RegistrationStatus.Rejected || !reg.Event.TicketEnabled) return NotFound();
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(reg.DataJson) ?? new();
        var e = reg.Event;
        return Ok(new
        {
            code, name = reg.Name, eventName = e.Name, startsAt = e.StartsAt, place = e.Place,
            tagline = e.TicketTagline, postText = e.TicketPostText,
            hasPhoto = data.ContainsKey("ticketPhoto"), hasSponsor = e.TicketSponsorPath is not null, eventId = e.Id,
        });
    }

    [HttpGet("api/tickets/{code}/photo")]
    public async Task<IActionResult> Photo(string code, [FromServices] ScopeDb db, [FromServices] IFileStorage files)
    {
        if (!Regex.IsMatch(code, "^[0-9A-F]{12}$")) return NotFound();
        var reg = await db.Registrations.FirstOrDefaultAsync(r => r.TicketCode == code);
        var data = reg is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(reg.DataJson);
        if (data is null || !data.TryGetValue("ticketPhoto", out var stored)) return NotFound();
        var path = files.GetFullPath(stored);
        if (path is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return PhysicalFile(path, MimeFor(stored));
    }

    // Sponsor logo for the ticket: the admin uploads it per event; the ticket page reads it as a normal same-API image.
    [HttpGet("api/events/{id:int}/sponsor-logo")]
    public async Task<IActionResult> Sponsor(int id, [FromServices] ScopeDb db, [FromServices] IFileStorage files)
    {
        var stored = await db.Events.Where(e => e.Id == id).Select(e => e.TicketSponsorPath).FirstOrDefaultAsync();
        var path = stored is null ? null : files.GetFullPath(stored);
        if (path is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=300";
        return PhysicalFile(path, MimeFor(stored!));
    }

    [HttpPost("api/events/{id:int}/sponsor-logo"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetSponsor(int id, IFormFile file, [FromServices] ScopeDb db, [FromServices] IFileStorage files)
    {
        var ev = await db.Events.FindAsync(id);
        if (ev is null) return NotFound();
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp") || file.Length is 0 or > 3_000_000) return BadRequest(new { error = "PNG, JPG or WEBP up to 3MB" });
        await using var s = file.OpenReadStream();
        ev.TicketSponsorPath = await files.SaveAsync(s, ext);
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpDelete("api/events/{id:int}/sponsor-logo"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ClearSponsor(int id, [FromServices] ScopeDb db)
    {
        var ev = await db.Events.FindAsync(id);
        if (ev is null) return NotFound();
        ev.TicketSponsorPath = null;
        await db.SaveChangesAsync();
        return NoContent();
    }
}
