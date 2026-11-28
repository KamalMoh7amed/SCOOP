using Microsoft.AspNetCore.Mvc;
using Scope.Application.Common;

namespace Scope.Api.Controllers;

/// Maps application-layer results to HTTP responses so controllers stay one line per endpoint.
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult ToResult(ServiceResult r) => r.Status switch
    {
        ServiceStatus.Ok => Ok(),
        ServiceStatus.NotFound => NotFound(),
        ServiceStatus.BadRequest => BadRequest(new { error = r.Error }),
        ServiceStatus.Unauthorized => Unauthorized(new { error = r.Error }),
        ServiceStatus.Conflict => Conflict(new { error = r.Error }),
        ServiceStatus.TooManyRequests => StatusCode(429, new { error = r.Error }),
        _ => Ok(),
    };

    protected IActionResult ToResult<T>(ServiceResult<T> r) =>
        r.Status == ServiceStatus.Ok ? Ok(r.Value) : ToResult((ServiceResult)r);

    protected IActionResult ToNoContent(ServiceResult r) =>
        r.Status == ServiceStatus.Ok ? NoContent() : ToResult(r);
}
