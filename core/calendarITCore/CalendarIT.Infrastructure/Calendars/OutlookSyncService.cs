using System.Data;
using System.Security.Cryptography;
using System.Text;
using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Domain;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using ICalCalendar = Ical.Net.Calendar;
using ICalEvent = Ical.Net.CalendarComponents.CalendarEvent;

namespace CalendarIT.Infrastructure.Calendars;

/// <summary>One-way, non-destructive Outlook snapshot upsert. Identity is private to the
/// account, original destination and Outlook folder. Never matches an unmanaged row by UID.
/// Missing items are not deleted: range exports may be partial.</summary>
public sealed class OutlookSyncService(AppDbContext db, TimeProvider timeProvider, QuotaOptions? quotaOptions = null)
    : IOutlookSyncService
{
    private readonly QuotaOptions quotas = quotaOptions ?? QuotaOptions.Default;
    private const int MaxComponents = 10_000;

    public async Task<OutlookSyncResult?> ApplyAsync(Guid userId, Guid calendarId, string folderKey, string ics,
        bool preview, CancellationToken cancellationToken = default)
    {
        if (folderKey.Length != 64 || !folderKey.All(Uri.IsHexDigit))
            throw new InvalidInputException("Invalid Outlook folder key.");

        // One atomic request; a competing write may fail instead of overwriting newer state.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var calendar = await db.Calendars.AsNoTracking().SingleOrDefaultAsync(
            c => c.Id == calendarId && c.OwnerUserId == userId && c.SourceUrl == null, cancellationToken);
        if (calendar is null) return null;

        ICalCalendar? parsed;
        try { parsed = ICalCalendar.Load(ics); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidInputException("Invalid Outlook iCalendar data.");
        }
        if (parsed is null || parsed.Events.Count > MaxComponents || parsed.Todos.Count > 0)
            throw new InvalidInputException("Expected an Outlook calendar export with at most 10,000 event components and no tasks.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var writer = new SeriesWriter(db);
        int created = 0, updated = 0, unchanged = 0, skipped = 0, adding = 0;
        var groups = parsed.Events.GroupBy(e => e.Uid ?? string.Empty, StringComparer.Ordinal).ToList();
        var keys = groups.Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .Select(g => Key(userId, calendarId, folderKey, g.Key)).ToList();
        // Keep query sizes below SQLite parameter limits and avoid loading unrelated events.
        var existing = new Dictionary<string, CalendarEvent>(StringComparer.Ordinal);
        foreach (var chunk in keys.Chunk(400))
        {
            var rows = await db.Events.Include(e => e.Attendees).Include(e => e.Reminders)
                .Include(e => e.Overrides).ThenInclude(o => o.Reminders)
                .Include(e => e.Overrides).ThenInclude(o => o.Attendees).AsSplitQuery()
                .Where(e => e.OutlookSourceKey != null && chunk.Contains(e.OutlookSourceKey)
                    && e.Calendar!.OwnerUserId == userId).ToListAsync(cancellationToken);
            foreach (var row in rows) existing.Add(row.OutlookSourceKey!, row);
        }

        var legacyUids = (await db.Events.AsNoTracking()
            .Where(e => e.CalendarId == calendarId && e.SeriesMasterId == null && e.OutlookSourceKey == null)
            .Select(e => e.Uid).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            if (string.IsNullOrWhiteSpace(group.Key) || group.Key.Length > ICalEventMapper.MaxUidLength
                || group.Count(e => e.RecurrenceIdentifier is null) != 1)
            {
                skipped++;
                continue;
            }

            var (master, overrides) = SeriesWriter.Split(group);
            if (master is null || overrides.Count > SeriesWriter.MaxOverrides
                || group.Any(e => e.Start is null || IsCancelled(e))
                || overrides.Any(e => ICalEventMapper.ReadRecurrenceIdUtc(e) is null)
                || overrides.Select(ICalEventMapper.ReadRecurrenceIdUtc).Distinct().Count() != overrides.Count)
            {
                skipped++;
                continue;
            }

            var key = Key(userId, calendarId, folderKey, group.Key);
            existing.TryGetValue(key, out var row);
            if (row is null && legacyUids.Contains(group.Key) ||
                row is not null && (row.CalendarId != calendarId || row.SeriesMasterId != null
                    || Protected(row) || row.Overrides.Any(Protected)))
            {
                skipped++; // never adopt old manual imports or modify invitations/moved events
                continue;
            }

            // Treat the entire series as private if any component is private; never publish
            // descriptions or subjects of a private occurrence via an otherwise public master.
            if (group.Any(IsPrivate))
                foreach (var ve in group) { ve.Summary = "Busy"; ve.Description = null; ve.Location = null; }

            int beforeOverrides = row?.Overrides.Count ?? 0;
            // Outlook owns exclusions in these mapped resources; an empty EXDATE really clears.
            if (row is not null) row.ExDates = null;
            var written = writer.Write(row, master, overrides, calendarId, row?.Uid ?? $"{Guid.NewGuid():N}@outlook.24seven",
                now, categories: null, replaceAlarms: false, inheritedCategoryId: calendar.DefaultCategoryId);
            written.OutlookSourceKey = key;
            // Only source fields are mapped; never import attendees, invitations, alarms or attachments.
            adding += Math.Max(0, written.Overrides.Count - beforeOverrides) + (row is null ? 1 : 0);

            if (row is null) created++;
            else if (HasChanges(written)) updated++;
            else
            {
                unchanged++;
                foreach (var entry in db.ChangeTracker.Entries<CalendarEvent>()
                    .Where(e => e.Entity.Id == written.Id || e.Entity.SeriesMasterId == written.Id))
                {
                    var stamp = entry.Property(e => e.UpdatedAt);
                    stamp.CurrentValue = stamp.OriginalValue;
                    stamp.IsModified = false;
                }
            }
        }

        await Quotas.EnsureEventsAsync(db, quotas, userId, adding, cancellationToken);
        if (preview)
        {
            await tx.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }
        else
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        return new OutlookSyncResult(created, updated, unchanged, skipped, preview);
    }

    private bool HasChanges(CalendarEvent master)
    {
        db.ChangeTracker.DetectChanges();
        return db.ChangeTracker.Entries<CalendarEvent>()
            .Where(e => e.Entity.Id == master.Id || e.Entity.SeriesMasterId == master.Id)
            .Any(e => e.State is EntityState.Added or EntityState.Deleted ||
                e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(CalendarEvent.UpdatedAt)));
    }

    private static bool Protected(CalendarEvent e) => e.InvitationStatus != null || e.OrganizerEmail != null
        || e.SourceOrganizerUserId != null || e.Attendees.Count != 0;

    private static bool IsPrivate(ICalEvent e) => e.Properties["CLASS"]?.Value?.ToString()?.ToUpperInvariant() is "PRIVATE" or "CONFIDENTIAL";
    private static bool IsCancelled(ICalEvent e) => string.Equals(e.Properties["STATUS"]?.Value?.ToString(), "CANCELLED", StringComparison.OrdinalIgnoreCase);
    private static string Key(Guid owner, Guid calendar, string folder, string uid) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{owner:N}:{calendar:N}:{folder.ToUpperInvariant()}:{uid}")));
}
