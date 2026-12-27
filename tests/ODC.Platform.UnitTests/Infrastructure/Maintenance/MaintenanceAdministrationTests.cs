using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// Planning, changing and ending a maintenance on PostgreSQL: one open window, the entries of the audit trail and who is told.
/// </summary>
public sealed class MaintenanceAdministrationTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The databases.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The process under test.
    /// </summary>
    private readonly MaintenanceProcess _process;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceAdministrationTests"/> class on emptied databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public MaintenanceAdministrationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
        _process = new MaintenanceProcess(database, _clock);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the administrator.
    /// </summary>
    private static Guid Actor => MaintenanceProcess.AdministratorId;

    /// <summary>
    /// Gets the moment.
    /// </summary>
    private DateTimeOffset Now => _clock.GetUtcNow();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _process.DisposeAsync();

    [Fact]
    public async Task A_planned_maintenance_is_saved_audited_and_known_at_once()
    {
        // A page sends its own offset; the database takes UTC alone.
        var starts = Now.AddHours(2).ToOffset(TimeSpan.FromHours(2));

        var id = await ScheduleAsync(Plan(starts));

        var window = Assert.Single(await _process.WindowsAsync());
        Assert.Equal((id, Actor, Now, true), (window.Id, window.CreatedById, window.AnnouncedFrom, window.IsOpen));
        Assert.Equal(starts, window.StartsAt);
        Assert.Equal(MaintenancePhase.Announced, _process.State.Phase);
        Assert.Equal(1, _process.Told);
        var entry = Assert.Single(await _process.TrailAsync());
        Assert.Equal((AuditActions.MaintenanceScheduled, Actor, id.ToString()), (entry.Action, entry.UserId, entry.EntityId));
        Assert.Equal("Повне закриття, з 2026-12-28 14:00 до 2026-12-28 15:00 за Києвом, завершується вручну", entry.Details);
    }

    [Fact]
    public async Task One_that_begins_at_once_leaves_both_entries()
    {
        await ScheduleAsync(Plan(null));

        Assert.Equal([AuditActions.MaintenanceScheduled, AuditActions.MaintenanceStarted], await ActionsAsync());
        Assert.Equal(Now, Assert.Single(await _process.WindowsAsync()).StartNotedAt);
        Assert.Equal(MaintenancePhase.Full, _process.State.Phase);
    }

    [Fact]
    public async Task While_one_is_open_no_other_is_planned()
    {
        await ScheduleAsync(Plan(Now.AddHours(2)));

        var second = await _process.AskAsync(a => a.ScheduleAsync(Plan(Now.AddDays(2)), Actor, Token));

        Assert.Equal(MaintenanceAdministration.ExistsCode, second.Error?.Code);
        Assert.Single(await _process.WindowsAsync());
        Assert.Equal([AuditActions.MaintenanceScheduled], await ActionsAsync());
    }

    [Fact]
    public async Task Of_several_planned_at_the_same_time_one_wins()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _process.AskAsync(a => a.ScheduleAsync(Plan(Now.AddHours(2)), Actor, Token))));

        Assert.Single(results, static r => r.IsSuccess);
        Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal(MaintenanceAdministration.ExistsCode, r.Error?.Code));
        Assert.Single(await _process.WindowsAsync());
        Assert.Equal([AuditActions.MaintenanceScheduled], await ActionsAsync());
    }

    [Fact]
    public async Task One_the_clock_ended_does_not_stand_in_the_way_of_the_next()
    {
        await ScheduleAsync(Plan(null) with { EndsAutomatically = true });
        _clock.Advance(TimeSpan.FromHours(1));

        await ScheduleAsync(Plan(Now.AddHours(2)));

        Assert.Equal([false, true], (await _process.WindowsAsync()).Select(static w => w.IsOpen).Order());
        Assert.Contains(AuditActions.MaintenanceEnded, await ActionsAsync());
    }

    [Fact]
    public async Task Wrong_times_are_refused_and_nothing_is_saved()
    {
        var backwards = await _process.AskAsync(a => a.ScheduleAsync(Plan(Now.AddHours(2)) with { EndsAt = Now.AddHours(1) }, Actor, Token));
        var tooLong = await _process.AskAsync(a => a.ScheduleAsync(Plan(null) with { EndsAt = Now.AddHours(73) }, Actor, Token));
        var tooEarly = await _process.AskAsync(a => a.ScheduleAsync(Plan(Now.AddDays(91)), Actor, Token));

        Assert.All([backwards, tooLong, tooEarly], static r => Assert.Equal("validation", r.Error?.Code));
        Assert.Empty(await _process.WindowsAsync());
        Assert.Empty(await _process.TrailAsync());
        Assert.Equal(0, _process.Told);
    }

    [Fact]
    public async Task A_change_names_the_state_it_was_made_from()
    {
        var id = await ScheduleAsync(Plan(Now.AddHours(2)));
        var plan = Plan(Now.AddHours(4)) with { Mode = MaintenanceMode.ReadOnly };

        Assert.True((await _process.AskAsync(a => a.ChangeAsync(id, plan, 1, Actor, Token))).IsSuccess);
        var stale = await _process.AskAsync(a => a.ChangeAsync(id, plan, 1, Actor, Token));
        var unknown = await _process.AskAsync(a => a.ChangeAsync(Guid.NewGuid(), plan, 1, Actor, Token));

        Assert.Equal("concurrency", stale.Error?.Code);
        Assert.Equal("not_found", unknown.Error?.Code);
        var window = Assert.Single(await _process.WindowsAsync());
        Assert.Equal((MaintenanceMode.ReadOnly, Now.AddHours(4), 2), (window.Mode, window.StartsAt, window.Revision));
        Assert.Equal([AuditActions.MaintenanceChanged, AuditActions.MaintenanceScheduled], await ActionsAsync());
    }

    [Fact]
    public async Task Ending_completes_what_began_and_cancels_what_did_not()
    {
        var planned = await ScheduleAsync(Plan(Now.AddHours(2)));
        var cancelled = await _process.AskAsync(a => a.EndAsync(planned, Actor, Token));
        var begun = await ScheduleAsync(Plan(null));
        _clock.Advance(TimeSpan.FromMinutes(10));
        var completed = await _process.AskAsync(a => a.EndAsync(begun, Actor, Token));
        var again = await _process.AskAsync(a => a.EndAsync(begun, Actor, Token));
        var changed = await _process.AskAsync(a => a.ChangeAsync(begun, Plan(Now.AddHours(2)), 2, Actor, Token));

        Assert.Equal(MaintenanceOutcome.Cancelled, cancelled.Value);
        Assert.Equal((true, MaintenanceOutcome.Completed), (completed.IsSuccess, completed.Value));
        Assert.Equal((MaintenanceAdministration.EndedCode, MaintenanceAdministration.EndedCode), (again.Error?.Code, changed.Error?.Code));
        Assert.Equal(MaintenancePhase.None, _process.State.Phase);
        Assert.Equal(
            [AuditActions.MaintenanceCancelled, AuditActions.MaintenanceEnded, AuditActions.MaintenanceScheduled, AuditActions.MaintenanceScheduled, AuditActions.MaintenanceStarted],
            await ActionsAsync());
    }

    [Fact]
    public async Task The_operator_works_with_the_open_window_and_is_named_in_the_trail()
    {
        Assert.Equal(MaintenanceAdministration.EndedCode, (await _process.AskAsync(a => a.EndAsync(null, null, Token))).Error?.Code);
        Assert.Equal(MaintenanceAdministration.EndedCode, (await _process.AskAsync(a => a.MoveEndAsync(Now.AddHours(3), Token))).Error?.Code);

        Assert.True((await _process.AskAsync(a => a.ScheduleAsync(Plan(null), null, Token))).IsSuccess);
        Assert.True((await _process.AskAsync(a => a.MoveEndAsync(Now.AddHours(3), Token))).IsSuccess);
        Assert.Equal(Now.AddHours(3), (await _process.AskAsync(a => a.FindOpenAsync(Token)))?.EndsAt);
        Assert.True((await _process.AskAsync(a => a.EndAsync(null, null, Token))).IsSuccess);

        Assert.Null(await _process.AskAsync(a => a.FindOpenAsync(Token)));
        Assert.All(await _process.TrailAsync(), static e => Assert.Equal((null, "maintenance"), (e.UserId, e.UserName)));

        // Nobody is connected to the process of a command: the worker's watch tells the pages.
        Assert.Equal(0, _process.Told);
    }

    [Fact]
    public async Task The_administrators_of_the_platform_are_told_at_an_address_they_proved()
    {
        _database.Reset();
        using var world = new TwoOrganizations(_database.MasterOptions, _database.OrganizationOptions);
        world.Admin.PasswordHash = "set";
        world.Admin.EmailConfirmed = false;
        world.HrA.PasswordHash = "set";
        world.HrA.EmailConfirmed = true;
        await world.Master.SaveChangesAsync(Token);
        var services = world.As(world.Admin, collection =>
        {
            collection.AddSingleton<TimeProvider>(_clock);
            collection.AddSingleton(Options.Create(new MaintenanceOptions()));
            collection.AddSingleton<MaintenanceState>();
            collection.AddSingleton<MaintenanceEmails>();
            collection.AddSingleton<MaintenanceAdministration>();
        });
        var administration = services.Get<MaintenanceAdministration>();

        var id = (await administration.ScheduleAsync(Plan(Now.AddHours(2)), world.Admin.Id, Token)).Value;
        Assert.Empty(world.Emails.Sent);

        world.Admin.EmailConfirmed = true;
        await world.Master.SaveChangesAsync(Token);
        Assert.True((await administration.EndAsync(id, world.Admin.Id, Token)).IsSuccess);

        var message = Assert.Single(world.Emails.Sent);
        Assert.Equal(("admin@example.com", "Скасовано обслуговування КОД"), (message.To, message.Subject));
        Assert.Contains("/admin/maintenance", message.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// An hour of maintenance that a person ends.
    /// </summary>
    /// <param name="startsAt">The start; nothing for now.</param>
    /// <returns>The plan.</returns>
    private MaintenancePlan Plan(DateTimeOffset? startsAt)
        => new(MaintenanceMode.Full, startsAt, (startsAt ?? Now).AddHours(1), null, false, null, null);

    /// <summary>
    /// Plans a maintenance as the administrator.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The window's identifier.</returns>
    private async Task<Guid> ScheduleAsync(MaintenancePlan plan)
    {
        var scheduled = await _process.AskAsync(a => a.ScheduleAsync(plan, Actor, Token));
        Assert.True(scheduled.IsSuccess, scheduled.Error?.Message);
        return scheduled.Value;
    }

    /// <summary>
    /// Reads the actions of the trail.
    /// </summary>
    /// <returns>The actions in alphabetical order.</returns>
    private async Task<IEnumerable<string>> ActionsAsync() => (await _process.TrailAsync()).Select(static e => e.Action).Order(StringComparer.Ordinal);
}
