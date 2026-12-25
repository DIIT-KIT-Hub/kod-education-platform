using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The reminders of the deadlines of appeals, and whom they reach.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealReminderTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task An_appeal_is_reminded_of_ahead_on_the_last_day_and_then_daily_up_to_the_limit()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));

        At(17, 9);
        Assert.Empty(await RemindAsync());
        At(18, 7);
        Assert.Empty(await RemindAsync());
        At(18, 9);
        Assert.Equal([id], await RemindAsync());
        Assert.Empty(await RemindAsync());
        At(19, 9);
        Assert.Empty(await RemindAsync());

        for (var day = 21; day < 27; day++)
        {
            At(day, 9);
            Assert.Equal([id], await RemindAsync());
            Assert.Empty(await RemindAsync());
        }

        At(27, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task One_day_has_one_mark_whichever_server_leaves_it()
    {
        _ = await TakeAsync(Manager, Received(World.World.A));
        At(18, 9);

        await Task.WhenAll(RemindAsync(), RemindAsync());

        await using var db = World.OpenContext();
        Assert.Equal(1, await db.AppealNotices.CountAsync(Token));
    }

    [Fact]
    public async Task The_executor_and_the_manager_are_told_and_the_answer_settles_it()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        Assert.Equal([(World.ReaderA.Id, NotificationKind.AppealAssigned)], await UnreadAsync());

        At(19, 9);
        await DeliverAsync(await RemindAsync());
        var soon = await UnreadAsync();
        Assert.Contains((World.ReaderA.Id, NotificationKind.AppealDueSoon), soon);
        Assert.Contains((Manager.Id, NotificationKind.AppealDueSoon), soon);

        At(23, 9);
        var overdue = await RemindAsync();
        await DeliverAsync(overdue);

        // The outbox may deliver an event twice.
        await DeliverAsync(overdue);
        var late = await UnreadAsync();
        Assert.DoesNotContain(late, static n => n.Kind == NotificationKind.AppealDueSoon);
        Assert.Equal(2, late.Count(static n => n.Kind == NotificationKind.AppealOverdue));

        Assert.True((await CloseAsync(Manager, id, new DateOnly(2026, 11, 23))).IsSuccess);
        Assert.Empty(await UnreadAsync());
        At(24, 9);
        Assert.Empty(await RemindAsync());
    }

    private void At(int day, int hour) => World.Clock.Now = new DateTimeOffset(2026, 11, day, hour, 30, 0, TimeSpan.FromHours(2)).ToUniversalTime();

    private async Task<List<Guid>> RemindAsync()
    {
        await using var db = World.OpenContext();
        var events = new DomainEvents();
        var answers = World.As(Manager, db).Get<AppealAnswers>();
        await new AppealReminders(db, events, answers, Options.Create(new AppealOptions()), Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
        return [.. events.TakeIntegrationEvents().OfType<AppealDue>().Select(static e => e.AppealId)];
    }

    private async Task DeliverAsync(List<Guid> appeals)
    {
        foreach (var id in appeals)
        {
            var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<AppealDue>>>().OfType<AppealNotifications>().Single();
            await reaction.HandleAsync(new AppealDue(id), Token);
        }
    }

    private async Task<List<(Guid UserId, NotificationKind Kind)>> UnreadAsync()
    {
        await using var db = World.OpenContext();
        var unread = await db.Set<Notification>().AsNoTracking()
            .Where(static n => n.ReadAt == null && (n.Kind == NotificationKind.AppealAssigned || n.Kind == NotificationKind.AppealDueSoon || n.Kind == NotificationKind.AppealOverdue))
            .Select(static n => new { n.UserId, n.Kind })
            .ToListAsync(Token);
        return unread.ConvertAll(static n => (n.UserId, n.Kind));
    }
}
