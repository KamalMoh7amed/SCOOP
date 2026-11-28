using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.Common;
using Scope.Application.DTOs;
using Scope.Application.Services;
using Scope.Domain.Entities;

namespace Scope.Api.Controllers;

[ApiController]
public class RegistrationsController(RegistrationService registrations) : ApiControllerBase
{
    // Public registration: no account needed
    [HttpPost("api/events/{eventId:int}/register"), RequestSizeLimit(30_000_000), EnableRateLimiting("register")]
    public async Task<IActionResult> Register(int eventId, [FromForm] IFormCollection form)
    {
        var submission = new RegisterSubmission
        {
            Values = form.Keys.ToDictionary(k => k, k => form[k].ToString()),
            Files = form.Files.Select(f => new SubmissionFile(f.Name, f.FileName, f.Length, () => f.OpenReadStream())).ToList(),
        };
        return ToResult(await registrations.Register(eventId, submission));
    }

    [HttpGet("api/events/{eventId:int}/registrations"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> List(int eventId, RegistrationStatus? status) => Ok(await registrations.List(eventId, status));

    [HttpPost("api/registrations/{id:int}/accept"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Accept(int id) => ToResult(await registrations.Accept(id));

    [HttpPost("api/registrations/{id:int}/reject"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reject(int id) => ToResult(await registrations.Reject(id));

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
}
