using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CalendarIT.Infrastructure.Calendars;

public sealed class CalendarSharingService(AppDbContext db) : ICalendarSharingService
{
    private readonly CalendarAccess access = new(db);

    public async Task<IReadOnlyList<CalendarShareDto>?> ListAsync(Guid ownerId, Guid calendarId,
        CancellationToken cancellationToken = default)
    {
        if (!await access.Owned(ownerId).AnyAsync(c => c.Id == calendarId && c.SourceUrl == null, cancellationToken))
            return null;

        return await (from s in db.CalendarShares.AsNoTracking()
                      join u in db.Users.AsNoTracking() on s.UserId equals u.Id
                      where s.CalendarId == calendarId
                      orderby u.Email
                      select new CalendarShareDto(u.Id, u.Email ?? string.Empty, s.CanEdit,
                          u.EmailConfirmed && u.DisabledAtUtc == null)).ToListAsync(cancellationToken);
    }

    public async Task<CalendarShareDto?> GrantAsync(Guid ownerId, Guid calendarId, GrantCalendarAccessRequest request,
        CancellationToken cancellationToken = default)
    {
        // Check ownership before looking up an email. Never provide a public account directory.
        if (!await access.Owned(ownerId).AnyAsync(c => c.Id == calendarId && c.SourceUrl == null, cancellationToken))
            return null;

        var normalized = request.Email.Trim().Normalize().ToUpperInvariant();
        var recipients = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized && u.EmailConfirmed && u.DisabledAtUtc == null && u.Id != ownerId)
            .Select(u => new { u.Id, u.Email }).Take(2).ToListAsync(cancellationToken);
        if (recipients.Count != 1)
            throw new InvalidInputException("Unable to share with that address. Use an existing active account other than your own.");

        var recipient = recipients[0];
        if (!await access.GrantAsync(ownerId, calendarId, recipient.Id, request.CanEdit, cancellationToken))
            throw new InvalidInputException("Unable to share with that address.");
        return new CalendarShareDto(recipient.Id, recipient.Email ?? string.Empty, request.CanEdit, true);
    }

    public Task<bool> RevokeAsync(Guid ownerId, Guid calendarId, Guid recipientId,
        CancellationToken cancellationToken = default) =>
        access.RevokeAsync(ownerId, calendarId, recipientId, cancellationToken);
}
