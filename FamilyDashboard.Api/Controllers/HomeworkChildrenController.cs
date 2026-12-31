using System.Security.Claims;
using FamilyDashboard.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyDashboard.Api.Controllers;

public sealed record StartRegistrationRequest(int? ReplaceTagId = null);

[ApiController]
[Authorize]
[Route("api/homework/children")]
public class HomeworkChildrenController(HomeworkService homework) : ControllerBase
{
    private string ParentId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await homework.ListChildrenAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ChildInput input, CancellationToken ct)
    {
        var r = await homework.CreateChildAsync(input, ct);
        return r.Ok ? Ok(r) : BadRequest(r);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] ChildInput input, CancellationToken ct) =>
        Reply(await homework.UpdateChildAsync(id, input, ct));

    [HttpPost("{id:int}/register-tag")]
    public async Task<IActionResult> Start(int id, [FromBody] StartRegistrationRequest? request, CancellationToken ct) =>
        Reply(await homework.StartRegistrationAsync(id, ParentId, request?.ReplaceTagId, ct));

    [HttpGet("{id:int}/register-tag")]
    public async Task<IActionResult> Status(int id, CancellationToken ct)
    {
        var status = await homework.GetRegistrationAsync(id, ParentId, ct);
        return status is null ? NotFound() : Ok(status);
    }

    [HttpPost("{id:int}/register-tag/test")]
    public async Task<IActionResult> RetryTest(int id, CancellationToken ct) =>
        Reply(await homework.RetryTestAsync(id, ParentId, ct));

    [HttpPost("{id:int}/register-tag/save")]
    public async Task<IActionResult> Save(int id, CancellationToken ct) =>
        Reply(await homework.SaveRegistrationAsync(id, ParentId, ct));

    [HttpDelete("{id:int}/register-tag")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        Reply(await homework.CancelRegistrationAsync(id, ParentId, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct) =>
        Reply(await homework.RemoveChildAsync(id, ct));

    private IActionResult Reply(ChildResult r) => r.Ok ? Ok(r) : Conflict(r);
}
