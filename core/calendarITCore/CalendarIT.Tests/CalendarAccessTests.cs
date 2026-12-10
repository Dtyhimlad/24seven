using CalendarIT.Domain;
using CalendarIT.Infrastructure.Calendars;
using CalendarIT.Infrastructure.Identity;
using CalendarIT.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CalendarIT.Tests;

public sealed class CalendarAccessTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext db;
    private readonly CalendarAccess access;
    private readonly Guid owner = Guid.NewGuid(), reader = Guid.NewGuid(), outsider = Guid.NewGuid();
    private readonly Guid calendar = Guid.NewGuid(), subscription = Guid.NewGuid();

    public CalendarAccessTests()
    {
        connection.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        foreach (var id in new[] { owner, reader, outsider })
            db.Users.Add(new ApplicationUser { Id = id, UserName = id.ToString(), EmailConfirmed = true });
        db.Calendars.AddRange(
            new Calendar { Id = calendar, OwnerUserId = owner, Name = "Work" },
            new Calendar { Id = subscription, OwnerUserId = owner, Name = "Holidays", SourceUrl = "https://example.com/feed.ics" });
        db.SaveChanges();
        access = new CalendarAccess(db);
    }

    [Fact]
    public async Task OwnerGrantUpgradeAndRevoke_DoNotChangeOwnership()
    {
        Assert.Empty(await access.Readable(reader).ToListAsync());
        Assert.True(await access.GrantAsync(owner, calendar, reader, false));
        Assert.Equal(calendar, (await access.Readable(reader).SingleAsync()).Id);
        Assert.Empty(await access.Writable(reader).ToListAsync());
        Assert.Empty(await access.Owned(reader).ToListAsync());
        Assert.True(await access.GrantAsync(owner, calendar, reader, true));
        Assert.Equal(calendar, (await access.Writable(reader).SingleAsync()).Id);
        Assert.False(await access.GrantAsync(reader, calendar, outsider, true));
        Assert.False(await access.RevokeAsync(reader, calendar, reader));
        Assert.Empty(await access.Readable(outsider).ToListAsync());
        Assert.True(await access.RevokeAsync(owner, calendar, reader));
        Assert.Empty(await access.Readable(reader).ToListAsync());
        Assert.Equal(owner, (await db.Calendars.FindAsync(calendar))!.OwnerUserId);
    }

    [Fact]
    public async Task InvalidAndInactiveRecipientsAndSubscriptionsAreRefused()
    {
        Assert.False(await access.GrantAsync(owner, calendar, owner, true));
        Assert.False(await access.GrantAsync(owner, subscription, reader, true));
        Assert.False(await access.GrantAsync(owner, calendar, Guid.NewGuid(), true));
        Assert.False(await access.Writable(owner).AnyAsync(c => c.Id == subscription));
        Assert.True(await access.GrantAsync(owner, calendar, reader, true));
        var user = (await db.Users.FindAsync(reader))!;
        user.DisabledAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Empty(await access.Readable(reader).ToListAsync());
        Assert.Empty(await access.Writable(reader).ToListAsync());
        Assert.False(await access.GrantAsync(owner, calendar, reader, false));
    }

    [Fact]
    public async Task DeletingCalendarCascadesGrants()
    {
        Assert.True(await access.GrantAsync(owner, calendar, reader, true));
        db.Calendars.Remove((await db.Calendars.FindAsync(calendar))!);
        await db.SaveChangesAsync();
        Assert.Empty(await db.CalendarShares.ToListAsync());
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
