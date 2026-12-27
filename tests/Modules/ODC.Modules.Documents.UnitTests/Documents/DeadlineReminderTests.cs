using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Deadlines.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The reminders of the deadlines: whom the round finds and when, that nobody is reminded twice, and whom the
/// notifications reach.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DeadlineReminderTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_participant_is_reminded_ahead_on_the_last_day_and_then_daily_up_to_the_limit()
    {
        // Sent on the 21st: the last day is the 24th.
        var id = await SendAsync(3, World.SignerA);
        Assert.Empty(await RemindAsync());

        At(23, 8);
        Assert.Equal([(id, 1, 0)], Shape(await RemindAsync()));
        Assert.Empty(await RemindAsync());
        At(23, 20);
        Assert.Empty(await RemindAsync());

        // Not before eight in the morning.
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
    public async Task Nobody_is_reminded_on_the_day_the_document_reached_them_nor_once_they_acted()
    {
        var id = await SendAsync(1, World.SignerA);
        Assert.Empty(await RemindAsync());

        At(22, 9);
        var shown = await ShownAsync(id);
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, shown, null))).IsSuccess);
        Assert.Empty(await RemindAsync());
        At(25, 9);
        Assert.Empty(await RemindAsync());
    }

    [Fact]
    public async Task A_moved_deadline_is_reminded_of_anew()
    {
        var id = await SendAsync(1, World.SignerA);
        At(23, 9);
        Assert.Equal([(id, 0, 1)], Shape(await RemindAsync()));
        Assert.True((await Member(World.AuthorA).SendAsync(new MoveDeadlineCommand(id, new DateOnly(2026, 10, 27), "Причина", await ShownAsync(id), 1))).IsSuccess);

        At(24, 9);
        Assert.Empty(await RemindAsync());
        At(26, 9);
        Assert.Equal([(id, 1, 0)], Shape(await RemindAsync()));
    }

    [Fact]
    public async Task A_server_that_loses_the_race_for_a_mark_reminds_nobody()
    {
        await SendAsync(1, World.SignerA);
        At(22, 9);

        await using var db = World.OpenContext(new FasterServer(() => World.OpenContext()));
        var reminded = await new DeadlineReminders(db, new DomainEvents(), Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);

        Assert.Equal(0, reminded);
        await using var check = World.OpenContext();
        Assert.Equal(1, await check.DocumentDeadlineNotices.CountAsync(Token));
    }

    [Fact]
    public async Task An_organization_that_fails_does_not_keep_the_others_from_their_reminders()
    {
        await SendAsync(1, World.SignerA);
        At(22, 9);
        await using var services = new ServiceCollection()
            .AddScoped<OrganizationContext>()
            .AddScoped(_ => World.OpenContext())
            .AddScoped<DomainEvents>()
            .AddScoped(provider => provider.GetRequiredService<OrganizationContext>().Require().Id == World.World.A.Id
                ? throw new InvalidOperationException("The database is down")
                : new DeadlineReminders(provider.GetRequiredService<OrganizationDbContext>(), provider.GetRequiredService<DomainEvents>(), Options.Create(new DeadlineOptions()), World.Clock))
            .BuildServiceProvider();
        var factory = services.GetRequiredService<IServiceScopeFactory>();
        var registry = World.As(World.RegistrarA).Get<OrganizationRegistry>();
        var scopes = new OrganizationScopes(factory, new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance);
        using var maintenance = new MaintenanceState(factory, World.Clock, NullLogger<MaintenanceState>.Instance);
        using var service = new DeadlineReminderService(registry, scopes, Options.Create(new DeadlineOptions()), new MaintenancePause(maintenance, Options.Create(new MaintenanceOptions()), World.Clock), World.Clock, NullLogger<DeadlineReminderService>.Instance);

        // The tests keep both organizations in one database: B's round finds what A's could not.
        Assert.Equal(1, await service.RunOnceAsync(Token));
    }

    [Fact]
    public async Task The_participants_are_told_and_the_author_only_of_what_is_overdue()
    {
        var id = await SendAsync(3, World.SignerA, World.SignerA2);
        At(23, 9);
        await DeliverAsync(await RemindAsync());
        Assert.Equal(Sorted((World.SignerA.Id, NotificationKind.DocumentDeadlineSoon), (World.SignerA2.Id, NotificationKind.DocumentDeadlineSoon)), Told());

        At(25, 9);
        var overdue = await RemindAsync();
        await DeliverAsync(overdue);

        // The outbox may deliver an event twice.
        await DeliverAsync(overdue);
        Assert.Equal(
            Sorted((World.SignerA.Id, NotificationKind.DocumentOverdue), (World.SignerA2.Id, NotificationKind.DocumentOverdue), (World.AuthorA.Id, NotificationKind.DocumentOverdueForAuthor)),
            Told());

        // Whoever acted is reminded of nothing any more; the author still waits for the other one.
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, await ShownAsync(id, World.SignerA), null))).IsSuccess);
        Assert.Equal(Sorted((World.SignerA2.Id, NotificationKind.DocumentOverdue), (World.AuthorA.Id, NotificationKind.DocumentOverdueForAuthor)), Told());

        Assert.True((await Member(World.SignerA2).SendAsync(new ApproveDocumentCommand(id, await ShownAsync(id, World.SignerA2), null))).IsSuccess);
        Assert.Empty(Told());
    }

    /// <summary>
    /// Puts notifications in the order the tests compare them in.
    /// </summary>
    /// <param name="told">The recipients and the kinds.</param>
    /// <returns>The same, sorted.</returns>
    private static List<(Guid UserId, NotificationKind Kind)> Sorted(params (Guid UserId, NotificationKind Kind)[] told)
        => [.. told.OrderBy(static t => t.UserId).ThenBy(static t => t.Kind)];

    /// <summary>
    /// The events as the tests compare them.
    /// </summary>
    /// <param name="events">The events.</param>
    /// <returns>The document, how many are reminded ahead and how many are late.</returns>
    private static List<(Guid Id, int Soon, int Overdue)> Shape(IReadOnlyList<DocumentDeadlineDue> events)
        => [.. events.Select(static e => (e.DocumentId, e.Soon.Count, e.Overdue.Count))];

    /// <summary>
    /// Sets the clock to an hour of October 2026 in Kyiv.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="hour">The hour.</param>
    private void At(int day, int hour) => World.Clock.Now = new DateTimeOffset(2026, 10, day, hour, 30, 0, TimeSpan.FromHours(day < 25 ? 3 : 2)).ToUniversalTime();

    /// <summary>
    /// Sends a document of author A to people who approve it on one stage.
    /// </summary>
    /// <param name="days">The deadline of the stage in days.</param>
    /// <param name="people">The people.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SendAsync(int days, params User[] people)
    {
        var stage = RouteOf.Stage([.. people.Select(static p => (p.Id, ParticipantRole.Approve))]) with { DaysLimit = days };
        return (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, [stage], Cades, true, Upload()))).Ok();
    }

    /// <summary>
    /// When a document was sent.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="reader">Who opens it: opening a document marks the reader's notifications about it read, so whoever acts next
    /// reads it, not the author whose notifications a test counts.</param>
    /// <returns>The moment.</returns>
    private async Task<DateTimeOffset> ShownAsync(Guid id, User? reader = null) => (await GetAsync(reader ?? World.AuthorA, id)).SubmittedAt!.Value;

    /// <summary>
    /// Runs a round on a context of its own.
    /// </summary>
    /// <returns>The events it raised.</returns>
    private async Task<IReadOnlyList<DocumentDeadlineDue>> RemindAsync()
    {
        await using var db = World.OpenContext();
        var events = new DomainEvents();
        var reminded = await new DeadlineReminders(db, events, Options.Create(new DeadlineOptions()), World.Clock).RunAsync(Token);
        List<DocumentDeadlineDue> raised = [.. events.TakeIntegrationEvents().OfType<DocumentDeadlineDue>()];
        Assert.Equal(reminded, raised.Sum(static e => e.Soon.Count + e.Overdue.Count));
        return raised;
    }

    /// <summary>
    /// Delivers the events to the notifications, as the outbox does.
    /// </summary>
    /// <param name="events">The events.</param>
    /// <returns>A task.</returns>
    private async Task DeliverAsync(IReadOnlyList<DocumentDeadlineDue> events)
    {
        foreach (var due in events)
        {
            var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<DocumentDeadlineDue>>>().OfType<DocumentDeadlineNotifications>().Single();
            await reaction.HandleAsync(due, Token);
        }
    }

    /// <summary>
    /// The unread notifications about deadlines.
    /// </summary>
    /// <returns>The recipients and the kinds.</returns>
    private List<(Guid UserId, NotificationKind Kind)> Told()
    {
        using var db = World.OpenContext();
        var unread = db.Set<Notification>().AsNoTracking()
            .Where(static n => n.ReadAt == null && (n.Kind == NotificationKind.DocumentDeadlineSoon || n.Kind == NotificationKind.DocumentOverdue || n.Kind == NotificationKind.DocumentOverdueForAuthor))
            .Select(static n => new { n.UserId, n.Kind })
            .ToList();
        return Sorted([.. unread.Select(static n => (n.UserId, n.Kind))]);
    }

    /// <summary>
    /// Another server that writes the same marks right before the first save.
    /// </summary>
    /// <param name="open">Opens the other server's context.</param>
    private sealed class FasterServer(Func<OrganizationDbContext> open) : SaveChangesInterceptor
    {
        /// <summary>
        /// Whether the other server was here already.
        /// </summary>
        private bool _done;

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_done)
            {
                _done = true;
                var marks = eventData.Context!.ChangeTracker.Entries<DocumentDeadlineNotice>().Select(static e => e.Entity).ToList();
                await using var db = open();
                db.DocumentDeadlineNotices.AddRange(marks.ConvertAll(static m => new DocumentDeadlineNotice(m.SignerId, m.DueAt, m.Day, m.Kind)));
                await db.SaveChangesAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
