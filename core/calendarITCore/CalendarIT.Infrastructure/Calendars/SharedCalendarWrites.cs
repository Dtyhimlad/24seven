using System.Data;
using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CalendarIT.Infrastructure.Calendars;

/// <summary>Resolve the resource owner only after checking the actor's explicit editor grant.
/// Reuse the owner's existing write paths for quota, recurrence and persistence semantics.
/// A delegate cannot change organizer/guest state or move a resource across calendar boundaries.</summary>
internal sealed class SharedCalendarWrites(AppDbContext db)
{
    internal sealed record Scope(Guid CalendarId, Guid OwnerId);

    public Task<Scope?> CalendarAsync(Guid actor, Guid calendarId, CancellationToken ct) =>
        new CalendarAccess(db).Writable(actor).AsNoTracking()
            .Where(c => c.Id == calendarId && c.OwnerUserId != actor)
            .Select(c => new Scope(c.Id, c.OwnerUserId)).SingleOrDefaultAsync(ct);

    public async Task<Scope?> EventAsync(Guid actor, Guid eventId, CancellationToken ct)
    {
        var permitted = new CalendarAccess(db).Writable(actor).Where(c => c.OwnerUserId != actor).Select(c => c.Id);
        var row = await db.Events.AsNoTracking().Where(e => e.Id == eventId && permitted.Contains(e.CalendarId))
            .Select(e => new { e.CalendarId, e.Calendar!.OwnerUserId, MasterId = e.SeriesMasterId ?? e.Id })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;

        // Check the whole series, including imported/received invitations and overrides.
        // Never allow a delegate to send/cancel/reply using somebody else's mail account.
        if (await db.Events.AnyAsync(e => (e.Id == row.MasterId || e.SeriesMasterId == row.MasterId) &&
            (e.InvitationStatus != null || e.OrganizerEmail != null || e.SourceOrganizerUserId != null || e.Attendees.Any()), ct))
            throw new InvalidInputException("Only the calendar owner can change appointments with invitations or guests.");

        return new Scope(row.CalendarId, row.OwnerUserId);
    }

    public Task<Scope?> TaskAsync(Guid actor, Guid taskId, CancellationToken ct)
    {
        var permitted = new CalendarAccess(db).Writable(actor).Where(c => c.OwnerUserId != actor).Select(c => c.Id);
        return db.Tasks.AsNoTracking().Where(t => t.Id == taskId && permitted.Contains(t.CalendarId))
            .Select(t => new Scope(t.CalendarId, t.Calendar!.OwnerUserId)).SingleOrDefaultAsync(ct);
    }

    // Re-check the permission and resource in the same serializable transaction as the write.
    // A grant can be revoked, a resource moved, or guests added after the initial lookup.
    public async Task<T> ExecuteAsync<T>(Scope expected, Func<Task<Scope?>> resolve,
        Func<Scope, Task<T>> write, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is { } existing)
        {
            if (existing.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
                throw new InvalidInputException("Shared calendar writes require a serializable transaction.");
            var checkedScope = await resolve();
            if (checkedScope != expected) throw new InvalidInputException("Calendar access changed. Refresh and try again.");
            return await write(checkedScope);
        }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var scope = await resolve();
        if (scope != expected) throw new InvalidInputException("Calendar access changed. Refresh and try again.");
        var result = await write(scope);
        await tx.CommitAsync(ct);
        return result;
    }

    public static void ValidateEvent(Scope scope, SaveEventRequest request)
    {
        if (request.CalendarId is { } target && target != scope.CalendarId)
            throw new InvalidInputException("Shared appointments cannot be moved to another calendar.");
        if (request.Attendees is { Count: > 0 })
            throw new InvalidInputException("Only the calendar owner can invite guests.");
    }

    public async Task ValidateTaskAsync(Scope scope, SaveTaskRequest request, CancellationToken ct)
    {
        if (request.CalendarId is { } target && target != scope.CalendarId)
            throw new InvalidInputException("Shared tasks cannot be moved to another calendar.");
        if (request.ParentId is { } parent && !await db.Tasks.AnyAsync(t => t.Id == parent && t.CalendarId == scope.CalendarId, ct))
            throw new InvalidInputException("The parent must be in the same shared calendar.");
    }
}
