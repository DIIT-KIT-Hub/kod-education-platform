using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;
using ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The reminders of the deadlines of appeals, and whom they reach.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealReminderTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The notifications about appeals.
    /// </summary>
    private static readonly List<NotificationKind> AppealKinds =
    [
        NotificationKind.AppealAssigned,
        NotificationKind.AppealDueSoon,
        NotificationKind.AppealOverdue,
        NotificationKind.AppealToReturn,
        NotificationKind.AppealFirstReview,
        NotificationKind.AppealExtensionNotice,
    ];

    [Fact]
    public async Task An_appeal_is_reminded_of_ahead_on_the_last_working_day_and_then_daily_up_to_the_limit()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));

        At(17, 9);
        Assert.Empty(await RemindAsync());
        At(18, 7);
        Assert.Empty(await RemindAsync());
        At(18, 9);
        Assert.Equal([new AppealDue(id)], await RemindAsync());
        Assert.Empty(await RemindAsync());
        At(19, 9);
        Assert.Empty(await RemindAsync());

        // The deadline is a Saturday: the Friday before is the last day anybody works.
        for (var day = 20; day < 27; day++)
        {
            At(day, 9);
            Assert.Equal([new AppealDue(id)], await RemindAsync());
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
    public async Task A_planned_return_is_reminded_of_before_its_last_working_day_and_until_it_is_made()
    {
        // By Saturday, 31 October.
        var id = await TakeAsync(Manager, Received(World.World.A) with { ReturnPlanned = AppealReturnReason.Improper });
        var due = new AppealDue(id, AppealDueSubject.Return);

        In(28);
        Assert.Empty(await RemindAsync());
        foreach (var day in new[] { 29, 30, 31 })
        {
            In(day);
            Assert.Equal([due], await RemindAsync());
            Assert.Empty(await RemindAsync());
        }

        At(2, 9);
        var late = await RemindAsync();
        Assert.Equal([due], late);
        await DeliverAsync(late);
        Assert.Contains((Manager.Id, NotificationKind.AppealToReturn), await UnreadAsync());

        Assert.True((await Member(Manager).SendAsync(new ReturnAppealCommand(id, AppealReturnReason.Improper, new DateOnly(2026, 11, 2), "Немає підпису", await AppealRevisionAsync(id)))).IsSuccess);
        await ProgressAsync(id);
        Assert.Empty(await UnreadAsync());

        // The outbox may deliver the reminder after the return.
        await DeliverAsync(late);
        Assert.Empty(await UnreadAsync());
        At(3, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task An_appeal_nobody_was_given_is_reminded_of_once_on_the_fifth_day()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var given = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        _ = await TakeAsync(Manager, Received(World.World.A) with { ReceivedOn = new DateOnly(2026, 10, 1), ReturnPlanned = AppealReturnReason.MissingData });

        In(23);
        Assert.DoesNotContain(await RemindAsync(), static e => e.Subject == AppealDueSubject.FirstReview);
        In(26);
        var due = Assert.Single(await RemindAsync(), static e => e.Subject == AppealDueSubject.FirstReview);
        Assert.Equal(id, due.AppealId);
        Assert.NotEqual(given, due.AppealId);
        await DeliverAsync([due]);
        Assert.Contains((Manager.Id, NotificationKind.AppealFirstReview), await UnreadAsync());

        Assert.True((await AssignAsync(Manager, id, World.World.A, World.ReaderA)).IsSuccess);
        await ProgressAsync(id);
        Assert.DoesNotContain(await UnreadAsync(), static n => n.Kind == NotificationKind.AppealFirstReview);
        In(27);
        Assert.DoesNotContain(await RemindAsync(), static e => e.Subject == AppealDueSubject.FirstReview);
    }

    [Fact]
    public async Task A_request_is_reminded_of_the_notice_instead_of_the_answer_while_it_can_be_given()
    {
        // Answered, or the extension told of, by Wednesday, 28 October.
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA, AppealKind.InformationRequest));

        In(26);
        Assert.Equal([new AppealDue(id)], await RemindAsync());
        In(27);
        Assert.Equal([new AppealDue(id, AppealDueSubject.ExtensionNotice)], await RemindAsync());
        In(28);
        var due = await RemindAsync();
        Assert.Equal([new AppealDue(id, AppealDueSubject.ExtensionNotice)], due);
        await DeliverAsync(due);
        Assert.Contains((World.ReaderA.Id, NotificationKind.AppealExtensionNotice), await UnreadAsync());

        In(29);
        var late = await RemindAsync();
        Assert.Equal([new AppealDue(id)], late);
        await DeliverAsync(late);
        var unread = await UnreadAsync();
        Assert.DoesNotContain(unread, static n => n.Kind == NotificationKind.AppealExtensionNotice);
        Assert.Contains((World.ReaderA.Id, NotificationKind.AppealOverdue), unread);
    }

    [Fact]
    public async Task Two_deadlines_of_an_appeal_entered_late_are_reminded_of_on_one_day_once_each()
    {
        // Answered by Saturday, 24 October; it was to be returned by the fourth.
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA) with { ReceivedOn = new DateOnly(2026, 9, 24) });
        Assert.True((await Member(Manager).SendAsync(new PlanAppealReturnCommand(id, AppealReturnReason.Improper, await AppealRevisionAsync(id)))).IsSuccess);
        In(22);

        var servers = await Task.WhenAll(RemindAsync(), RemindAsync());

        Assert.Equal([AppealDueSubject.Answer, AppealDueSubject.Return], servers.SelectMany(static e => e).Select(static e => e.Subject).Order());
        await using var db = World.OpenContext();
        Assert.Equal(2, await db.AppealNotices.CountAsync(n => n.AppealId == id, Token));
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

    [Fact]
    public async Task A_registrar_who_moved_to_another_unit_is_no_manager_of_the_appeal()
    {
        // Review R2-E04: manager HR registered the appeal in HR and works in a unit of the subsidiary now.
        var id = await TakeAsync(ManagerHr, Received(World.World.AHr));
        Assert.Equal([ManagerHr.Id], await ManagersAsync(id));
        var (person, elsewhere) = (ManagerHr.Id, World.World.SDev.Id);
        await using (var db = World.OpenContext())
        {
            _ = await db.StaffPositions.Where(p => p.UserId == person).ExecuteUpdateAsync(s => s.SetProperty(static p => p.OrganizationUnitId, elsewhere), Token);
        }

        Assert.Equal([Manager.Id], await ManagersAsync(id));

        // Without anybody whose role grants it there, whoever holds it personally is told.
        await using (var db = World.OpenContext())
        {
            _ = await db.StaffPositions.Where(p => p.UserId == Manager.Id).ExecuteUpdateAsync(s => s.SetProperty(static p => p.OrganizationUnitId, elsewhere), Token);
            var reader = await db.Members.Include(static m => m.PermissionOverrides).SingleAsync(m => m.Id == ViewerHr.Id, Token);
            reader.SetPermissionOverrides([Permissions.Appeals.Manage], []);
            await db.SaveChangesAsync(Token);
        }

        Assert.Equal([ViewerHr.Id], await ManagersAsync(id));
    }

    private async Task<IReadOnlyList<Guid>> ManagersAsync(Guid id)
    {
        await using var db = World.OpenContext();
        var facts = await new ODC.Modules.Documents.PublicApi.AppealFacts(db, new Catalog(World.World.Master), World.Clock).GetAsync(id, Token);
        return facts!.Managers;
    }

    private void At(int day, int hour) => World.Clock.Now = new DateTimeOffset(2026, 11, day, hour, 30, 0, TimeSpan.FromHours(2)).ToUniversalTime();

    private void In(int octoberDay) => World.Clock.Now = new DateTimeOffset(2026, 10, octoberDay, 9, 30, 0, TimeSpan.Zero);

    private async Task<List<AppealDue>> RemindAsync()
    {
        await using var db = World.OpenContext();
        var events = new DomainEvents();
        var answers = World.As(Manager, db).Get<AppealAnswers>();
        await new AppealReminders(db, events, answers, new WorkCalendars(db), Options.Create(new AppealOptions()), Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
        return [.. events.TakeIntegrationEvents().OfType<AppealDue>()];
    }

    private async Task DeliverAsync(List<AppealDue> events)
    {
        foreach (var due in events)
        {
            var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<AppealDue>>>().OfType<AppealNotifications>().Single();
            await reaction.HandleAsync(due, Token);
        }
    }

    private async Task ProgressAsync(Guid id)
    {
        var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<AppealProgressed>>>().OfType<AppealNotifications>().Single();
        await reaction.HandleAsync(new AppealProgressed(id, Manager.Id, AppealStep.Changed), Token);
    }

    private async Task<List<(Guid UserId, NotificationKind Kind)>> UnreadAsync()
    {
        await using var db = World.OpenContext();
        var unread = await db.Set<Notification>().AsNoTracking()
            .Where(static n => n.ReadAt == null && AppealKinds.Contains(n.Kind))
            .Select(static n => new { n.UserId, n.Kind })
            .ToListAsync(Token);
        return unread.ConvertAll(static n => (n.UserId, n.Kind));
    }
}
