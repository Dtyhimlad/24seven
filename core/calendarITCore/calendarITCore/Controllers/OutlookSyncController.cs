using System.ComponentModel.DataAnnotations;
using calendarITCore.Extensions;
using CalendarIT.Application.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace calendarITCore.Controllers;

[ApiController]
[Authorize]
[Route("api/calendars/{calendarId:guid}/outlook")]
public sealed class OutlookSyncController(IOutlookSyncService outlook) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType<OutlookSyncResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Sync(Guid calendarId, [FromQuery, Required, StringLength(64, MinimumLength = 64)] string folderKey,
        [FromQuery] bool preview = true, CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(Request.Body);
        var ics = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(ics)) return BadRequest(new { error = "Empty calendar export." });
        var result = await outlook.ApplyAsync(User.GetUserId(), calendarId, folderKey, ics, preview, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}
