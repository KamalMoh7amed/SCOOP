using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scope.Application.DTOs;
using Scope.Application.Services;

namespace Scope.Api.Controllers;

[ApiController, Route("api/events")]
public class EventsController(EventService events) : ApiControllerBase
{
    // Public: open events
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await events.ListOpen());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id) => ToResult(await events.Get(id));

    [HttpGet("admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminList() => Ok(await events.AdminList());

    [HttpGet("{id:int}/admin"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdminGet(int id) => ToResult(await events.AdminGet(id));

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(EventDto dto) => ToResult(await events.Create(dto));

    [HttpPut("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, EventDto dto) => ToResult(await events.Update(id, dto));

    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id) => ToNoContent(await events.Delete(id));
}
