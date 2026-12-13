using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

/// The public payment page a registrant reaches from the link sent after registering. No account needed:
/// the link itself carries a random token that only matches their registration.
[ApiController, Route("api/pay")]
public class PaymentController(RegistrationService registrations) : ApiControllerBase
{
    [HttpGet("{token}"), AllowAnonymous, EnableRateLimiting("register")]
    public async Task<IActionResult> Get(string token) => ToResult(await registrations.PaymentView(token));

    [HttpPost("{token}"), AllowAnonymous, RequestSizeLimit(30_000_000), EnableRateLimiting("register")]
    public async Task<IActionResult> Submit(string token, [FromForm] IFormCollection form)
    {
        var proof = form.Files.FirstOrDefault(f => f.Name == "paymentProof");
        var pay = new PaymentSubmission
        {
            Method = form["paymentMethod"].ToString(),
            Reference = form["paymentReference"].ToString(),
            Proof = proof is null ? null : new SubmissionFile(proof.Name, proof.FileName, proof.Length, () => proof.OpenReadStream()),
        };
        return ToResult(await registrations.SubmitPayment(token, pay));
    }
}
