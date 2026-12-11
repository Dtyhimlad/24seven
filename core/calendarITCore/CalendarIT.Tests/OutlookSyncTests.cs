using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Domain;
using CalendarIT.Infrastructure.Calendars;
using CalendarIT.Infrastructure.Identity;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CalendarIT.Tests;

public sealed class OutlookSyncTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext db;
    private readonly OutlookSyncService sync;
    private readonly Guid owner = Guid.NewGuid(), other = Guid.NewGuid(), calendar = Guid.NewGuid();
    private static readonly string Folder = new('A', 64);

    public OutlookSyncTests()
    {
        connection.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        db.Users.AddRange(new ApplicationUser { Id = owner, UserName = "owner" },
            new ApplicationUser { Id = other, UserName = "other", EmailConfirmed = true });
        db.Calendars.Add(new Calendar { Id = calendar, Name = "Outlook", OwnerUserId = owner });
        db.SaveChanges();
        sync = new OutlookSyncService(db, TimeProvider.System);
    }

    private static string Ics(string summary, string uid = "outlook-uid", string extra = "") =>
        $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nBEGIN:VEVENT\r\nUID:{uid}\r\nDTSTART:20261210T100000Z\r\nDTEND:20261210T110000Z\r\nSUMMARY:{summary}\r\n{extra}END:VEVENT\r\nEND:VCALENDAR\r\n";

    [Fact]
    public async Task PreviewThenApply_StableIdentityAndNoDuplicate()
    {
        var preview = await sync.ApplyAsync(owner, calendar, Folder, Ics("First"), true);
        Assert.Equal(1, preview!.Created);
        Assert.Empty(await db.Events.ToListAsync());
        var first = await sync.ApplyAsync(owner, calendar, Folder, Ics("First"), false);
        Assert.Equal(1, first!.Created);
        var original = await db.Events.AsNoTracking().SingleAsync();
        var unchanged = await sync.ApplyAsync(owner, calendar, Folder, Ics("First"), false);
        Assert.Equal(1, unchanged!.Unchanged);
        Assert.Equal(original.UpdatedAt, (await db.Events.AsNoTracking().SingleAsync()).UpdatedAt);
        var changed = await sync.ApplyAsync(owner, calendar, Folder, Ics("Moved"), false);
        Assert.Equal(1, changed!.Updated);
        var final = await db.Events.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, final.Id);
        Assert.Equal("Moved", final.Title);
        Assert.NotNull(final.OutlookSourceKey);
        var empty = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nEND:VCALENDAR\r\n";
        await sync.ApplyAsync(owner, calendar, Folder, empty, false);
        Assert.Single(await db.Events.ToListAsync());
    }

    [Fact]
    public async Task OnlyOwnerCanSync_ManualEventsAreNotAdopted_AndPrivateDetailsAreMasked()
    {
        db.Events.Add(new CalendarEvent { Id = Guid.NewGuid(), CalendarId = calendar, Uid = "legacy", Title = "Manual" });
        await db.SaveChangesAsync();
        var access = new CalendarAccess(db);
        Assert.True(await access.GrantAsync(owner, calendar, other, true));
        Assert.Null(await sync.ApplyAsync(other, calendar, Folder, Ics("Denied"), false));
        var skipped = await sync.ApplyAsync(owner, calendar, Folder, Ics("Overwrite", "legacy"), false);
        Assert.Equal(1, skipped!.Skipped);
        Assert.Equal("Manual", (await db.Events.SingleAsync()).Title);

        await sync.ApplyAsync(owner, calendar, Folder, Ics("Confidential"), false);
        await sync.ApplyAsync(owner, calendar, Folder,
            Ics("Private title", extra: "CLASS:PRIVATE\r\nDESCRIPTION:Private description\r\nLOCATION:Private place\r\n"), false);
        var mapped = await db.Events.SingleAsync(e => e.OutlookSourceKey != null);
        Assert.Equal("Busy", mapped.Title);
        Assert.Null(mapped.Description);
        Assert.Null(mapped.Location);
        Assert.Empty(await db.Attendees.ToListAsync());
        Assert.Empty(await db.Reminders.ToListAsync());
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
