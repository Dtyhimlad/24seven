using CalendarIT.Application;
using CalendarIT.Application.Calendars;
using CalendarIT.Infrastructure.Calendars;
using CalendarIT.Infrastructure.Identity;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CalendarIT.Tests;

public sealed class CalendarSharingReadTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext db;
    private readonly CalendarService calendars;
    private readonly EventService events;
    private readonly CalendarSharingService sharing;
    private readonly Guid owner = Guid.NewGuid(), reader = Guid.NewGuid(), outsider = Guid.NewGuid();

    public CalendarSharingReadTests()
    {
        connection.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        foreach (var (id, email) in new[] { (owner, "owner@example.test"), (reader, "reader@example.test"), (outsider, "other@example.test") })
            db.Users.Add(new ApplicationUser { Id = id, UserName = email, NormalizedUserName = email.ToUpperInvariant(),
                Email = email, NormalizedEmail = email.ToUpperInvariant(), EmailConfirmed = true });
        db.SaveChanges();
        calendars = new CalendarService(db, TimeProvider.System);
        events = new EventService(db, TimeProvider.System, new FakeInvitationMailer(), new InternalInvitationDelivery(db, TimeProvider.System));
        sharing = new CalendarSharingService(db);
    }

    [Fact]
    public async Task Sharing_ListsAndSearchesLiveEvents_RevocationRemovesAccess()
    {
        var shared = await calendars.CreateAsync(owner, new SaveCalendarRequest { Name = "Office" });
        var secret = await calendars.CreateAsync(owner, new SaveCalendarRequest { Name = "Private" });
        var now = DateTimeOffset.UtcNow;
        var item = await events.CreateAsync(owner, new SaveEventRequest { CalendarId = shared.Id, Title = "Shared meeting", Start = now });
        await events.CreateAsync(owner, new SaveEventRequest { CalendarId = secret.Id, Title = "Private meeting", Start = now });
        Assert.Null(await events.GetByIdAsync(reader, item.Id));
        Assert.Null(await sharing.ListAsync(reader, shared.Id));
        Assert.Null(await sharing.GrantAsync(outsider, shared.Id, new GrantCalendarAccessRequest { Email = "reader@example.test" }));
        Assert.NotNull(await sharing.GrantAsync(owner, shared.Id, new GrantCalendarAccessRequest { Email = "READER@example.test", CanEdit = true }));
        Assert.True(Assert.Single((await sharing.ListAsync(owner, shared.Id))!).CanEdit);
        var list = await calendars.ListAsync(reader);
        Assert.Equal(2, list.Count);
        Assert.Equal("reader", Assert.Single(list.Where(c => c.Id == shared.Id)).AccessRole);
        Assert.Contains(list, c => c.Name == "Personal" && c.AccessRole == "owner");
        Assert.DoesNotContain(list, c => c.Id == secret.Id);
        Assert.Equal(item.Id, (await events.GetByIdAsync(reader, item.Id))!.Id);
        Assert.Equal(item.Id, Assert.Single(await events.GetEventsAsync(reader, now.AddDays(-1), now.AddDays(1))).Id);
        Assert.Equal(item.Id, Assert.Single(await events.SearchAsync(reader, "meeting", 8)).Id);
        Assert.Null(await events.GetByIdAsync(outsider, item.Id));
        Assert.Null(await events.UpdateAsync(reader, item.Id, new SaveEventRequest { Title = "Denied", Start = now }));
        Assert.False(await events.DeleteAsync(reader, item.Id, null));
        await Assert.ThrowsAsync<InvalidInputException>(() => events.CreateAsync(reader,
            new SaveEventRequest { CalendarId = shared.Id, Title = "Denied", Start = now }));
        Assert.Equal(DeleteCalendarResult.NotFound, await calendars.DeleteAsync(reader, shared.Id));
        Assert.True(await sharing.RevokeAsync(owner, shared.Id, reader));
        Assert.Null(await events.GetByIdAsync(reader, item.Id));
        Assert.Empty(await events.SearchAsync(reader, "meeting", 8));
        Assert.Single(await calendars.ListAsync(reader));
        Assert.NotNull(await events.GetByIdAsync(owner, item.Id));
    }

    [Fact]
    public async Task SharedRecurringEventsAndTasks_RemainReadOnly()
    {
        var shared = await calendars.CreateAsync(owner, new SaveCalendarRequest { Name = "Office" });
        var now = DateTimeOffset.UtcNow;
        var series = await events.CreateAsync(owner, new SaveEventRequest
        {
            CalendarId = shared.Id, Title = "Daily", Start = now, Recurrence = "FREQ=DAILY;COUNT=3",
        });
        var tasks = new TaskService(db, TimeProvider.System);
        var task = await tasks.CreateAsync(owner, new SaveTaskRequest { CalendarId = shared.Id, Title = "Follow up" });
        await sharing.GrantAsync(owner, shared.Id, new GrantCalendarAccessRequest { Email = "reader@example.test", CanEdit = true });

        Assert.Equal(3, (await events.GetEventsAsync(reader, now.AddDays(-1), now.AddDays(4))).Count);
        Assert.Null(await events.UpsertOccurrenceAsync(reader, series.Id, now, new SaveEventRequest { Title = "Denied", Start = now }));
        Assert.Equal(task.Id, Assert.Single(await tasks.ListAsync(reader, includeDone: false)).Id);
        Assert.Equal(task.Id, (await tasks.GetAsync(reader, task.Id))!.Id);
        Assert.Null(await tasks.SetDoneAsync(reader, task.Id, true));
        Assert.False(await tasks.DeleteAsync(reader, task.Id));
        Assert.True(await sharing.RevokeAsync(owner, shared.Id, reader));
        Assert.Empty(await tasks.ListAsync(reader, includeDone: true));
        Assert.Null(await tasks.GetAsync(reader, task.Id));
        Assert.NotNull(await tasks.GetAsync(owner, task.Id));
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
