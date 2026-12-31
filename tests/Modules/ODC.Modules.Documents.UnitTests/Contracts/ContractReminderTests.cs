using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The reminders of the contracts: each once, none of a contract that was changed or closed, and the prolongation the cabinet
/// records by itself.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ContractReminderTests(PostgresDatabase database) : ContractTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The kinds of notifications about the term of a contract.
    /// </summary>
    private static readonly NotificationKind[] Kinds = [NotificationKind.ContractExpiring, NotificationKind.ContractNoticeDeadline, NotificationKind.ContractExpired];

    [Fact]
    public async Task An_ending_contract_is_reminded_of_at_every_mark_once_and_after_its_end()
    {
        await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 12, 31) });
        Assert.Equal(0, await RunAsync());

        At(2026, 11, 1);
        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());
        At(2026, 12, 1);
        Assert.Equal(1, await RunAsync());
        At(2026, 12, 24);
        Assert.Equal(1, await RunAsync());
        At(2026, 12, 31);
        Assert.Equal(0, await RunAsync());
        At(2027, 1, 1);
        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());

        Assert.Equal(
            [(ContractNoticeKind.Expired, 0), (ContractNoticeKind.Expiring, 7), (ContractNoticeKind.Expiring, 30), (ContractNoticeKind.Expiring, 60)],
            await NoticesAsync());
    }

    [Fact]
    public async Task A_contract_close_to_its_end_gets_one_reminder_and_a_long_ended_one_none()
    {
        await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 10, 25) });
        await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 6, 1) });
        var draft = await DraftAsync();
        Assert.True((await SetAsync(World.AuthorA, draft, Terms with { EndsOn = new DateOnly(2026, 10, 25) })).IsSuccess);

        Assert.Equal(1, await RunAsync());

        Assert.Equal([(ContractNoticeKind.Expiring, 7)], await NoticesAsync());
    }

    [Fact]
    public async Task A_contract_that_prolongs_itself_is_reminded_of_until_the_last_day_to_refuse_and_goes_on()
    {
        // Ten days are left of the thirty: the mark of thirty days is the closest one reached.
        var id = await ContractAsync(Prolonged());
        Assert.Equal(1, await RunAsync());
        At(2026, 10, 23);
        Assert.Equal(0, await RunAsync());
        At(2026, 10, 30);
        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());
        At(2026, 10, 31);
        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());
        At(2026, 11, 30);
        Assert.Equal(0, await RunAsync());
        Assert.Equal([(ContractNoticeKind.NoticeDeadline, 0), (ContractNoticeKind.NoticeDeadline, 7), (ContractNoticeKind.NoticeDeadline, 30)], await NoticesAsync());

        At(2026, 12, 1);
        Assert.Equal(0, await RunAsync());

        var card = await CardAsync(World.AuthorA, id);
        Assert.Equal(new DateOnly(2027, 11, 30), card.Terms!.EndsOn);
        Assert.Equal(new DateOnly(2027, 10, 31), card.Terms.NoticeOn);
        var change = Assert.Single(card.Changes);
        Assert.Null(change.ChangedBy);
        Assert.Equal(ContractField.EndsOn, Assert.Single(change.Fields).Field);
        Assert.Contains(AuditActions.ContractTermsChanged, World.Audit.Actions());
    }

    [Fact]
    public async Task The_last_day_to_refuse_a_prolongation_is_reminded_of_ahead()
    {
        await ContractAsync(Prolonged());

        // Review R9-E03: the last day to refuse is 31 October, a week before it is one of the marks of the guide.
        At(2026, 10, 24);

        Assert.Equal(1, await RunAsync());
    }

    [Fact]
    public async Task A_missed_last_day_to_refuse_is_still_told_of_before_the_contract_goes_on()
    {
        await ContractAsync(Prolonged());

        // Review R9-E03: nothing ran on 31 October, a maintenance or a stopped worker.
        At(2026, 11, 2);

        Assert.Equal(1, await RunAsync());
        Assert.Equal(0, await RunAsync());
    }

    [Fact]
    public async Task A_terminated_contract_neither_goes_on_nor_is_reminded_of()
    {
        var id = await ContractAsync(Prolonged());
        await TerminateAsync(id);

        At(2026, 10, 31);
        Assert.Equal(0, await RunAsync());
        At(2026, 12, 1);
        Assert.Equal(0, await RunAsync());

        Assert.Equal(new DateOnly(2026, 11, 30), (await CardAsync(World.AuthorA, id)).Terms!.EndsOn);
    }

    [Fact]
    public async Task The_responsible_person_and_the_author_are_told_until_the_terms_change_or_the_contract_is_closed()
    {
        var end = new DateOnly(2026, 11, 10);
        var id = await ContractAsync(Terms with { EndsOn = end, ResponsibleId = World.ReaderA.Id });

        await DeliverAsync(new ContractReminderDue(id, end, ContractReminder.Expiring));
        await DeliverAsync(new ContractReminderDue(id, end, ContractReminder.Expiring));
        Assert.Equal([NotificationKind.ContractExpiring], await ToldAsync(World.ReaderA, id));
        Assert.Equal([NotificationKind.ContractExpiring], await ToldAsync(World.AuthorA, id));
        Assert.Empty(await ToldAsync(World.RegistrarA, id));

        var later = end.AddYears(1);
        Assert.True((await SetAsync(World.RegistrarA, id, Terms with { EndsOn = later, ResponsibleId = World.ReaderA.Id })).IsSuccess);
        Assert.Empty(await ToldAsync(World.ReaderA, id));

        // A reminder of the former end that comes late says nothing.
        await DeliverAsync(new ContractReminderDue(id, end, ContractReminder.Expiring));
        Assert.Empty(await ToldAsync(World.ReaderA, id));

        await DeliverAsync(new ContractReminderDue(id, later, ContractReminder.Expired));
        Assert.Equal([NotificationKind.ContractExpired], await ToldAsync(World.ReaderA, id));
        await TerminateAsync(id);
        Assert.Empty(await ToldAsync(World.ReaderA, id));
    }

    [Fact]
    public async Task A_contract_whose_keepers_left_is_told_of_to_whoever_manages_documents()
    {
        // Review R9-E10: with the author and the responsible person gone the reminder reached nobody.
        var end = new DateOnly(2026, 11, 10);
        var id = await ContractAsync(Terms with { EndsOn = end, ResponsibleId = World.ReaderA.Id });
        List<Guid> gone = [World.AuthorA.Id, World.ReaderA.Id];
        await using (var db = World.OpenContext())
        {
            _ = await db.StaffPositions.Where(p => gone.Contains(p.UserId)).ExecuteDeleteAsync(Token);
        }

        await DeliverAsync(new ContractReminderDue(id, end, ContractReminder.Expiring));

        Assert.Equal([NotificationKind.ContractExpiring], await ToldAsync(World.RegistrarA, id));
        Assert.Empty(await ToldAsync(World.AuthorA, id));
        Assert.Empty(await ToldAsync(World.SignerA, id));
    }

    [Fact]
    public async Task Every_reminder_of_the_last_day_to_refuse_is_a_notification_of_its_own()
    {
        // Only a new notification goes out by e-mail: one that repeats an unread one stays in the cabinet.
        var id = await ContractAsync(Prolonged());
        var day = new DateOnly(2026, 10, 31);
        At(2026, 10, 24);
        await DeliverAsync(new ContractReminderDue(id, day, ContractReminder.NoticeDeadline));
        At(2026, 10, 31);
        await DeliverAsync(new ContractReminderDue(id, day, ContractReminder.NoticeDeadline));

        await using var db = World.OpenContext();
        Assert.Equal(2, await db.Set<Notification>().CountAsync(n => n.UserId == World.AuthorA.Id && n.EntityId == id && n.Kind == NotificationKind.ContractNoticeDeadline, Token));
    }

    /// <summary>
    /// Terms that prolong themselves by a year on the last of November; the last day to refuse is the last of October.
    /// </summary>
    /// <returns>The terms.</returns>
    private static ContractTermValues Prolonged()
        => Terms with { EndsOn = new DateOnly(2026, 11, 30), Prolongation = ContractProlongation.Automatic, ProlongationMonths = 12, NoticeDays = 30 };

    /// <summary>
    /// Sets the clock to noon of a day.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="day">The day.</param>
    private void At(int year, int month, int day) => World.Clock.Now = new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Runs a round of the reminders on a context of its own.
    /// </summary>
    /// <returns>How many contracts were reminded of.</returns>
    private async Task<int> RunAsync()
    {
        await using var db = World.OpenContext();
        return await new ContractReminders(db, World.Audit, Options.Create(new ContractOptions()), Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
    }

    /// <summary>
    /// The marks of the reminders sent.
    /// </summary>
    /// <returns>Their kinds with the days ahead, the shortest first.</returns>
    private async Task<List<(ContractNoticeKind Kind, int Days)>> NoticesAsync()
    {
        await using var db = World.OpenContext();
        return (await db.ContractNotices.AsNoTracking().OrderBy(static n => n.Days).ToListAsync(Token)).ConvertAll(static n => (n.Kind, n.Days));
    }

    /// <summary>
    /// Terminates a contract.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task TerminateAsync(Guid id)
    {
        var shown = (await CardAsync(World.RegistrarA, id)).ChangedAt!.Value;
        Assert.True((await Member(World.RegistrarA).SendAsync(new TerminateContractCommand(id, new DateOnly(2026, 10, 21), "Причина", shown))).IsSuccess);
    }

    /// <summary>
    /// Delivers a reminder.
    /// </summary>
    /// <param name="reminder">The event.</param>
    /// <returns>A task.</returns>
    private async Task DeliverAsync(ContractReminderDue reminder)
    {
        var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<ContractReminderDue>>>().OfType<ContractNotifications>().Single();
        await reaction.HandleAsync(reminder, Token);
    }

    /// <summary>
    /// The unread notifications of a person about the term of a contract.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>Their kinds.</returns>
    private async Task<List<NotificationKind>> ToldAsync(User user, Guid id)
    {
        await using var db = World.OpenContext();
        return await db.Set<Notification>()
            .Where(n => n.UserId == user.Id && n.EntityId == id && n.ReadAt == null && Kinds.Contains(n.Kind))
            .Select(static n => n.Kind)
            .ToListAsync(Token);
    }
}
