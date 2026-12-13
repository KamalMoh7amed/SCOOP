using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.Common;
using Scope.Application.Common.Security;
using Scope.Application.DTOs;
using Scope.Application.Interfaces;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController, EnableRateLimiting("quiz")]
public class QuizController(QuizService quizzes, IWebHostEnvironment env) : ApiControllerBase
{
    static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    { [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp" };

    /// Admin attaches an image to one question. Stored under wwwroot/uploads/q and served as a static file.
    [HttpPost("api/questions/{questionId:int}/image"), Authorize(Roles = "Admin"), RequestSizeLimit(3_000_000)]
    public async Task<IActionResult> QuestionImage(int questionId, IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName);
        if (file.Length == 0 || file.Length > 2_500_000 || !ImageTypes.ContainsKey(ext))
            return BadRequest(new { error = "Image must be a PNG, JPG or WebP up to 2.5 MB" });
        var dir = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", "q");
        Directory.CreateDirectory(dir);
        var name = $"{questionId}-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        await using (var fs = System.IO.File.Create(Path.Combine(dir, name))) await file.CopyToAsync(fs);
        return ToResult(await quizzes.SetQuestionImage(questionId, $"/uploads/q/{name}"));
    }

    // ---- Admin ----
    [HttpGet("api/events/{eventId:int}/quizzes"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminList(int eventId) => Ok(await quizzes.AdminList(eventId));

    [HttpPost("api/events/{eventId:int}/quizzes"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(int eventId, QuizDto dto) => ToResult(await quizzes.Create(eventId, dto));

    /// The QR for the public quiz link, ready to print or show at the door. The link is built from the
    /// configured frontend URL, so it is right on the live site and on a preview host alike.
    [HttpGet("api/quizzes/{quizId:int}/qr.png"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Qr(int quizId, [FromServices] IQuizRepository repo,
        [FromServices] Microsoft.Extensions.Options.IOptions<AppOptions> options, [FromQuery] string? baseUrl = null)
    {
        var quiz = await repo.FindAsync(quizId);
        if (quiz is null || string.IsNullOrWhiteSpace(quiz.PublicCode)) return NotFound();
        // The admin screen passes the address it is open on, so the QR matches the host people will use.
        var root = (string.IsNullOrWhiteSpace(baseUrl) || !baseUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? options.Value.FrontendUrl : baseUrl).TrimEnd('/');
        var link = $"{root}/q/{quiz.PublicCode}";
        using var gen = new QRCoder.QRCodeGenerator();
        using var data = gen.CreateQrCode(link, QRCoder.QRCodeGenerator.ECCLevel.M);
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(10, new byte[] { 13, 57, 96, 255 }, new byte[] { 255, 255, 255, 255 });
        Response.Headers.CacheControl = "no-store";
        return File(png, "image/png");
    }

    [HttpPut("api/quizzes/{quizId:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int quizId, QuizDto dto) => ToResult(await quizzes.Update(quizId, dto));

    [HttpDelete("api/quizzes/{quizId:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Remove(int quizId) => ToNoContent(await quizzes.Remove(quizId));

    [HttpPost("api/quizzes/{quizId:int}/publish"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Publish(int quizId, PublishDto dto) => ToResult(await quizzes.SetPublish(quizId, dto.Publish));

    [HttpPost("api/quizzes/{quizId:int}/open"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> SetOpen(int quizId, OpenDto dto) => ToResult(await quizzes.SetOpen(quizId, dto.Open));

    [HttpGet("api/quizzes/{quizId:int}/results"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Results(int quizId) => ToResult(await quizzes.Results(quizId));

    [HttpGet("api/quizzes/{quizId:int}/results.csv"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResultsCsv(int quizId)
    {
        var r = await quizzes.ResultsCsv(quizId);
        if (r.Status != ServiceStatus.Ok) return ToResult(r);
        return File(r.Value!.Content, "text/csv", r.Value.DownloadName);
    }

    /// New public code for the quiz link and its QR.
    [HttpPost("api/quizzes/{quizId:int}/public-code"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> RotatePublicCode(int quizId) => ToResult(await quizzes.RotatePublicCode(quizId));

    /// Who tried to get in through the public link, including the ones turned away.
    [HttpGet("api/quizzes/{quizId:int}/entries"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Entries(int quizId, [FromQuery] int take = 200) => ToResult(await quizzes.EntryLogs(quizId, take));

    // ---- Participant (accepted users, quiz must be open) ----
    [HttpPost("api/quizzes/{quizId:int}/start"), Authorize]
    public async Task<IActionResult> Start(int quizId) => ToResult(await quizzes.Start(quizId, User.UserId()));

    [HttpGet("api/quizzes/{quizId:int}/state"), Authorize]
    public async Task<IActionResult> GetState(int quizId) => ToResult(await quizzes.GetState(quizId, User.UserId()));

    [HttpPost("api/quizzes/{quizId:int}/answer"), Authorize]
    public async Task<IActionResult> Answer(int quizId, AnswerDto dto) => ToResult(await quizzes.Answer(quizId, User.UserId(), dto));

    [HttpPost("api/quizzes/{quizId:int}/exit"), Authorize]
    public async Task<IActionResult> Exit(int quizId) => ToResult(await quizzes.Exit(quizId, User.UserId()));

    /// The participant left the quiz before finishing: recorded with the time, excluded from the ranking.
    [HttpPost("api/quizzes/{quizId:int}/leave"), Authorize]
    public async Task<IActionResult> Leave(int quizId) => ToResult(await quizzes.Leave(quizId, User.UserId()));
}
