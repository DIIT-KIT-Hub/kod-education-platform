using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.UnitTests.Resolutions;

/// <summary>
/// The reminders of the last days of resolutions, and whom they reach.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ResolutionReminderTests(PostgresDatabase database) : ResolutionTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task People_are_reminded_ahead_on_the_last_day_and_then_daily_up_to_the_limit()
    {
        var id = await GiveAsync(3);
        Assert.Empty(await RemindAsync());

        At(23, 8);
        Assert.Equal([(id, 1, 0)], Shape(await RemindAsync()));
        Assert.Empty(await RemindAsync());
        At(24, 7);
        Assert.Empty(await RemindAsync());
        At(24, 8);
        Assert.Equal([(id, 1, 0)], Shape(await RemindAsync()));

        for (var day = 25; day < 30; day++)
        {
            At(day, 9);
            Assert.Equal([(id, 0, 1)], Shape(await RemindAsync()));
            Assert.Empty(await RemindAsync());
        }

        At(30, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task A_moved_day_is_reminded_of_anew_and_a_report_ends_the_reminders()
    {
        var id = await GiveAsync(1);
        At(23, 9);
        Assert.Equal([(id, 0, 1)], Shape(await RemindAsync()));
        Assert.True((await Member(Head).SendAsync(new MoveResolutionDueCommand(id, new DateOnly(2026, 10, 27), "Причина", await ResolutionRevisionAsync(id)))).IsSuccess);

        At(24, 9);
        Assert.Empty(await RemindAsync());
        At(26, 9);
        Assert.Equal([(id, 1, 0)], Shape(await RemindAsync()));
        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
        At(28, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task The_author_is_told_of_what_is_overdue_and_a_report_settles_it()
    {
        var id = await GiveAsync(3);
        At(23, 9);
        await DeliverAsync(await RemindAsync());
        Assert.Equal([(World.ReaderA.Id, NotificationKind.ResolutionDueSoon)], await UnreadAsync());
        await using (var db = World.OpenContext())
        {
            // The last day is a Saturday: no working day is left after this Friday.
            Assert.Equal("2026-10-24;0", await db.Set<Notification>().Where(static n => n.Kind == NotificationKind.ResolutionDueSoon).Select(static n => n.Code).SingleAsync(Token));
        }

        At(25, 9);
        var overdue = await RemindAsync();
        await DeliverAsync(overdue);

        // The outbox may deliver an event twice.
        await DeliverAsync(overdue);
        var told = await UnreadAsync();
        Assert.Equal(2, told.Count);
        Assert.Contains((World.ReaderA.Id, NotificationKind.ResolutionOverdue), told);
        Assert.Contains((Head.Id, NotificationKind.ResolutionOverdueForAuthor), told);

        Assert.True((await ReportAsync(World.ReaderA, id)).IsSuccess);
        Assert.Empty(await UnreadAsync());
    }

    [Fact]
    public async Task One_day_has_one_mark_whichever_server_leaves_it()
    {
        await GiveAsync(1);
        At(22, 9);
        await Task.WhenAll(RemindAsync(), RemindAsync());

        await using var db = World.OpenContext();
        Assert.Equal(1, await db.ResolutionNotices.CountAsync(Token));
    }

    private static List<(Guid Id, int Soon, int Overdue)> Shape(IReadOnlyList<ResolutionDue> events)
        => [.. events.Select(static e => (e.ResolutionId, e.Soon.Count, e.Overdue.Count))];

    private void At(int day, int hour) => World.Clock.Now = new DateTimeOffset(2026, 10, day, hour, 30, 0, TimeSpan.FromHours(day < 25 ? 3 : 2)).ToUniversalTime();

    private async Task<Guid> GiveAsync(int days)
    {
        var document = await RegisterAsync(submit: true, World.SignerA);
        return (await WriteAsync(Head, document, Today.AddDays(days), Leads(World.ReaderA), Told(World.SignerA2))).Ok();
    }

    private async Task<IReadOnlyList<ResolutionDue>> RemindAsync()
    {
        await using var db = World.OpenContext();
        var events = new DomainEvents();
        await new ResolutionReminders(db, events, Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
        return [.. events.TakeIntegrationEvents().OfType<ResolutionDue>()];
    }

    private async Task DeliverAsync(IReadOnlyList<ResolutionDue> events)
    {
        foreach (var due in events)
        {
            var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<ResolutionDue>>>().OfType<ResolutionNotifications>().Single();
            await reaction.HandleAsync(due, Token);
        }
    }

    private async Task<List<(Guid UserId, NotificationKind Kind)>> UnreadAsync()
    {
        await using var db = World.OpenContext();
        var unread = await db.Set<Notification>().AsNoTracking()
            .Where(static n => n.ReadAt == null && (n.Kind == NotificationKind.ResolutionDueSoon || n.Kind == NotificationKind.ResolutionOverdue || n.Kind == NotificationKind.ResolutionOverdueForAuthor))
            .Select(static n => new { n.UserId, n.Kind })
            .ToListAsync(Token);
        return unread.ConvertAll(static n => (n.UserId, n.Kind));
    }
}
