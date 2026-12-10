using calendarITCore.Extensions;
using CalendarIT.Application.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace calendarITCore.Controllers;

/// <summary>Owner-only management of explicit calendar grants.</summary>
[ApiController]
[Authorize]
[Route("api/calendars/{id:guid}/shares")]
public sealed class CalendarSharingController(ICalendarSharingService sharing) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CalendarShareDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(Guid id, CancellationToken cancellationToken)
    {
        var grants = await sharing.ListAsync(User.GetUserId(), id, cancellationToken);
        return grants is null ? NotFound() : Ok(grants);
    }

    [HttpPut]
    [ProducesResponseType<CalendarShareDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Grant(Guid id, GrantCalendarAccessRequest request, CancellationToken cancellationToken)
    {
        var grant = await sharing.GrantAsync(User.GetUserId(), id, request, cancellationToken);
        return grant is null ? NotFound() : Ok(grant);
    }

    [HttpDelete("{recipientId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Revoke(Guid id, Guid recipientId, CancellationToken cancellationToken)
        => await sharing.RevokeAsync(User.GetUserId(), id, recipientId, cancellationToken) ? NoContent() : NotFound();
}
