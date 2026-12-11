using CalendarIT.Domain;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CalendarIT.Infrastructure.Calendars;

/// <summary>Central calendar access policy. Shared writes are restricted by resource-specific
/// rules; a calendar grant never grants access to the owner's other resources.</summary>
public sealed class CalendarAccess(AppDbContext db)
{
    public IQueryable<Calendar> Owned(Guid userId) =>
        db.Calendars.Where(c => c.OwnerUserId == userId);

    public IQueryable<Calendar> Readable(Guid userId) =>
        db.Calendars.Where(c => c.OwnerUserId == userId ||
            (c.SourceUrl == null && db.CalendarShares.Any(s => s.CalendarId == c.Id && s.UserId == userId
                && db.Users.Any(u => u.Id == userId && u.EmailConfirmed && u.DisabledAtUtc == null))));

    public IQueryable<Calendar> Writable(Guid userId) =>
        db.Calendars.Where(c => c.SourceUrl == null && (c.OwnerUserId == userId ||
            db.CalendarShares.Any(s => s.CalendarId == c.Id && s.UserId == userId && s.CanEdit
                && db.Users.Any(u => u.Id == userId && u.EmailConfirmed && u.DisabledAtUtc == null))));

    /// <summary>Grant or change an existing active account's access. Only the owner may grant.</summary>
    public async Task<bool> GrantAsync(Guid ownerId, Guid calendarId, Guid recipientId, bool canEdit,
        CancellationToken cancellationToken = default)
    {
        if (ownerId == recipientId ||
            !await Owned(ownerId).AnyAsync(c => c.Id == calendarId && c.SourceUrl == null, cancellationToken) ||
            !await db.Users.AnyAsync(u => u.Id == recipientId && u.EmailConfirmed && u.DisabledAtUtc == null, cancellationToken))
            return false;

        var share = await db.CalendarShares.SingleOrDefaultAsync(
            s => s.CalendarId == calendarId && s.UserId == recipientId, cancellationToken);
        if (share is null)
            db.CalendarShares.Add(new CalendarShare { CalendarId = calendarId, UserId = recipientId, CanEdit = canEdit });
        else
            share.CanEdit = canEdit;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Only the owner may revoke a grant. Repeated revocations are harmless.</summary>
    public async Task<bool> RevokeAsync(Guid ownerId, Guid calendarId, Guid recipientId,
        CancellationToken cancellationToken = default)
    {
        if (!await Owned(ownerId).AnyAsync(c => c.Id == calendarId, cancellationToken))
            return false;
        await db.CalendarShares.Where(s => s.CalendarId == calendarId && s.UserId == recipientId)
            .ExecuteDeleteAsync(cancellationToken);
        return true;
    }
}
