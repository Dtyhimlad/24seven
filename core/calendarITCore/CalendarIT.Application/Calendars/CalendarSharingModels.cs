using System.ComponentModel.DataAnnotations;

namespace CalendarIT.Application.Calendars;

/// <summary>CanEdit grants resource editing, subject to calendar boundaries and invitation restrictions.</summary>
public sealed record CalendarShareDto(Guid UserId, string Email, bool CanEdit, bool Active);

public sealed class GrantCalendarAccessRequest
{
    [Required, EmailAddress, MaxLength(320)]
    public string Email { get; init; } = string.Empty;
    public bool CanEdit { get; init; }
}

public interface ICalendarSharingService
{
    Task<IReadOnlyList<CalendarShareDto>?> ListAsync(Guid ownerId, Guid calendarId, CancellationToken cancellationToken = default);
    Task<CalendarShareDto?> GrantAsync(Guid ownerId, Guid calendarId, GrantCalendarAccessRequest request, CancellationToken cancellationToken = default);
    Task<bool> RevokeAsync(Guid ownerId, Guid calendarId, Guid recipientId, CancellationToken cancellationToken = default);
}
