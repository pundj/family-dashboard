using FamilyDashboard.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyDashboard.Api.Controllers;

public sealed record TapRequest(string Uid);
public sealed record SimulateTapRequest(int? ChildId = null, string? Uid = null);
public sealed record ApproveRequest(int? ActiveMinutesOverride);

[ApiController]
[Route("api/homework")]
public class HomeworkController(IHomeworkService homework) : ControllerBase
{
    [HttpPost("tap")]
    public async Task<ActionResult<TapResult>> Tap([FromBody] TapRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Uid)) return BadRequest("Uid is required.");
        return Ok(await homework.TapAsync(request.Uid, ct));
    }

    [HttpPost("simulate-tap")]
    public async Task<ActionResult<TapResult>> SimulateTap([FromBody] SimulateTapRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Uid))
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();
            return Ok(await homework.SimulateCardAsync(request.Uid, ct));
        }
        if (request.ChildId is not { } childId) return BadRequest("ChildId or Uid is required.");
        return Ok(await homework.SimulateTapAsync(childId, ct));
    }

    [HttpGet("today")]
    public async Task<ActionResult<HomeworkTodayDto>> Today(CancellationToken ct) =>
        Ok(await homework.GetTodayAsync(ct));

    [Authorize]
    [HttpPost("children/{childId:int}/pause")]
    public async Task<IActionResult> Pause(int childId, CancellationToken ct) =>
        await homework.PauseAsync(childId, ct) ? NoContent() : Conflict("No running session.");

    [Authorize]
    [HttpPost("children/{childId:int}/resume")]
    public async Task<IActionResult> Resume(int childId, CancellationToken ct) =>
        await homework.ResumeAsync(childId, ct) ? NoContent() : Conflict("No paused session.");

    [Authorize]
    [HttpPost("sessions/{sessionId:int}/approve")]
    public async Task<IActionResult> Approve(int sessionId, [FromBody] ApproveRequest? request, CancellationToken ct) =>
        await homework.ApproveAsync(sessionId, User.Identity?.Name ?? "parent", request?.ActiveMinutesOverride, ct)
            ? NoContent() : Conflict("Session is not waiting for approval.");

    [Authorize]
    [HttpPost("sessions/{sessionId:int}/reject")]
    public async Task<IActionResult> Reject(int sessionId, CancellationToken ct) =>
        await homework.RejectAsync(sessionId, User.Identity?.Name ?? "parent", ct)
            ? NoContent() : Conflict("Session is not waiting for approval.");

    [Authorize]
    [HttpPost("tags/{tagId:int}/deactivate")]
    public async Task<IActionResult> DeactivateTag(int tagId, CancellationToken ct) =>
        await homework.SetTagActiveAsync(tagId, false, ct) ? NoContent() : NotFound();
}
