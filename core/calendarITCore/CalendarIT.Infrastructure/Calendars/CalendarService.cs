using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Calendar = CalendarIT.Domain.Calendar;

namespace CalendarIT.Infrastructure.Calendars;

/// <summary>EF Core-backed <see cref="ICalendarService"/>. Reads include explicit grants; management remains scoped by owner.</summary>
public sealed class CalendarService(AppDbContext db, TimeProvider timeProvider, QuotaOptions? quotaOptions = null) : ICalendarService
{
    private readonly QuotaOptions quotas = quotaOptions ?? QuotaOptions.Default;

    public async Task<IReadOnlyList<CalendarDto>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        // A shared calendar must never suppress creation of the user's own default.
        if (!await db.Calendars.AnyAsync(c => c.OwnerUserId == userId, cancellationToken))
            await CreateEntityAsync(userId, DefaultCalendar.Name, null, cancellationToken);

        var calendars = await new CalendarAccess(db).Readable(userId).AsNoTracking()
            .OrderBy(c => c.OwnerUserId != userId).ThenBy(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id, c.Name, c.OwnerUserId, Count = c.Events.Count(e => e.SeriesMasterId == null),
                c.DefaultCategoryId, c.DefaultReminders, c.SourceUrl, c.RefreshMinutes, c.LastFetchedUtc, c.LastFetchError,
                CanEdit = db.CalendarShares.Any(g => g.CalendarId == c.Id && g.UserId == userId && g.CanEdit),
            }).ToListAsync(cancellationToken);

        // Foreign category IDs and owner reminder defaults are not used in the recipient's editor.
        return calendars.Select(c => c.OwnerUserId == userId
            ? new CalendarDto(c.Id, c.Name, c.Count, c.DefaultCategoryId, DefaultReminders.Parse(c.DefaultReminders),
                SubscriptionOf(c.SourceUrl, c.RefreshMinutes, c.LastFetchedUtc, c.LastFetchError))
            : new CalendarDto(c.Id, c.Name, c.Count, AccessRole: c.CanEdit ? "editor" : "reader")).ToList();
    }

    public async Task<CalendarDto> CreateAsync(Guid userId, SaveCalendarRequest request, CancellationToken cancellationToken = default)
    {
        var categoryId = await OwnedCategoryAsync(userId, request.DefaultCategoryId, cancellationToken);
        var id = await ClientIds.ResolveAsync(db.Calendars, id => c => c.Id == id, request.Id, cancellationToken);
        var entity = await CreateEntityAsync(userId, request.Name.Trim(), categoryId, cancellationToken, id);
        return new CalendarDto(entity.Id, entity.Name, 0, entity.DefaultCategoryId, []);
    }

    public async Task<CalendarDto?> RenameAsync(Guid userId, Guid calendarId, SaveCalendarRequest request, CancellationToken cancellationToken = default)
    {
        var entity = await db.Calendars
            .SingleOrDefaultAsync(c => c.Id == calendarId && c.OwnerUserId == userId, cancellationToken);
        if (entity is null)
        {
            return null;
        }

        entity.Name = request.Name.Trim();
        entity.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(entity, cancellationToken);
    }

    public async Task<CalendarDto?> SetDefaultCategoryAsync(
        Guid userId, Guid calendarId, Guid? categoryId, CancellationToken cancellationToken = default)
    {
        var entity = await db.Calendars
            .SingleOrDefaultAsync(c => c.Id == calendarId && c.OwnerUserId == userId, cancellationToken);
        if (entity is null)
        {
            return null;
        }

        entity.DefaultCategoryId = await OwnedCategoryAsync(userId, categoryId, cancellationToken);
        entity.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        // A CalDAV client decides from the CTag whether to re-read the calendar, and its events'
        // exported category just changed — so the change has to show there too.
        await db.Events
            .Where(e => e.CalendarId == entity.Id && e.CategoryId == null && e.SeriesMasterId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.UpdatedAt, entity.UpdatedAt), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(entity, cancellationToken);
    }

    public async Task<CalendarDto?> SetDefaultRemindersAsync(
        Guid userId, Guid calendarId, IReadOnlyList<ReminderInput> reminders, CancellationToken cancellationToken = default)
    {
        var entity = await db.Calendars
            .SingleOrDefaultAsync(c => c.Id == calendarId && c.OwnerUserId == userId, cancellationToken);
        if (entity is null)
        {
            return null;
        }

        // Defaults only seed new events in the web editor: nothing synced changes, so the
        // calendar's CTag (UpdatedAt) is left alone.
        entity.DefaultReminders = DefaultReminders.Format(reminders);
        await db.SaveChangesAsync(cancellationToken);
        return await ToDtoAsync(entity, cancellationToken);
    }

    public async Task<DeleteCalendarResult> DeleteAsync(Guid userId, Guid calendarId, CancellationToken cancellationToken = default)
    {
        var entity = await db.Calendars
            .SingleOrDefaultAsync(c => c.Id == calendarId && c.OwnerUserId == userId, cancellationToken);
        if (entity is null)
        {
            return DeleteCalendarResult.NotFound;
        }

        // Every account keeps at least one calendar of its own — events need somewhere to live,
        // and a subscription isn't such a place. Subscriptions themselves can always go.
        var writable = await db.Calendars.CountAsync(c => c.OwnerUserId == userId && c.SourceUrl == null, cancellationToken);
        if (entity.SourceUrl is null && writable <= 1)
        {
            return DeleteCalendarResult.LastCalendar;
        }

        db.Calendars.Remove(entity); // cascade deletes the calendar's events
        await db.SaveChangesAsync(cancellationToken);
        return DeleteCalendarResult.Deleted;
    }

    /// <summary>The category id when it's one of the user's; null passes through as "none".</summary>
    private async Task<Guid?> OwnedCategoryAsync(Guid userId, Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is not { } id)
        {
            return null;
        }
        return await db.Categories.AnyAsync(c => c.Id == id && c.OwnerUserId == userId, cancellationToken)
            ? id
            : throw new InvalidInputException("That category doesn't exist.");
    }

    internal async Task<CalendarDto> ToDtoAsync(Calendar entity, CancellationToken cancellationToken)
    {
        var count = await db.Events.CountAsync(e => e.CalendarId == entity.Id && e.SeriesMasterId == null, cancellationToken);
        return new CalendarDto(entity.Id, entity.Name, count, entity.DefaultCategoryId, DefaultReminders.Parse(entity.DefaultReminders),
            SubscriptionOf(entity.SourceUrl, entity.RefreshMinutes, entity.LastFetchedUtc, entity.LastFetchError));
    }

    /// <summary>A subscription as the client sees it — with any password in the URL masked.</summary>
    internal static CalendarSubscriptionDto? SubscriptionOf(string? url, int? refreshMinutes, DateTime? lastFetched, string? lastError)
    {
        if (url is null)
        {
            return null;
        }
        var shown = url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.UserInfo))
        {
            var user = uri.UserInfo.Split(':')[0];
            shown = new UriBuilder(uri) { UserName = user, Password = uri.UserInfo.Contains(':') ? "***" : string.Empty }.Uri.AbsoluteUri;
        }
        return new CalendarSubscriptionDto(
            shown, refreshMinutes ?? 360,
            lastFetched is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null,
            lastError);
    }

    private async Task<Calendar> CreateEntityAsync(
        Guid userId, string name, Guid? defaultCategoryId, CancellationToken cancellationToken, Guid? id = null)
    {
        await Quotas.EnsureCalendarsAsync(db, quotas, userId, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entity = new Calendar
        {
            Id = id ?? Guid.NewGuid(),
            OwnerUserId = userId,
            Name = string.IsNullOrWhiteSpace(name) ? "Untitled" : name,
            DefaultCategoryId = defaultCategoryId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Calendars.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return entity;
    }
}
