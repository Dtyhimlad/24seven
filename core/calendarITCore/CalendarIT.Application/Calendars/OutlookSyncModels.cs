namespace CalendarIT.Application.Calendars;

public sealed record OutlookSyncResult(int Created, int Updated, int Unchanged, int Skipped, bool Preview);

public interface IOutlookSyncService
{
    Task<OutlookSyncResult?> ApplyAsync(Guid userId, Guid calendarId, string folderKey, string ics,
        bool preview, CancellationToken cancellationToken = default);
}
