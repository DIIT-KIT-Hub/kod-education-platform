using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// The maintenance as a process knows it, and the watch that keeps it current, on PostgreSQL.
/// </summary>
public sealed class MaintenanceStateTests : IClassFixture<PostgresDatabase>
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
    /// Initializes a new instance of the <see cref="MaintenanceStateTests"/> class on emptied databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public MaintenanceStateTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_phase_is_none_until_the_window_is_read_and_then_follows_the_clock()
    {
        await using var here = new MaintenanceProcess(_database, _clock);
        await using var there = new MaintenanceProcess(_database, _clock);
        await ScheduleAsync(here, TimeSpan.FromHours(1), endsAutomatically: true);

        Assert.Equal(MaintenancePhase.Announced, here.State.Phase);
        Assert.Equal(MaintenancePhase.None, there.State.Phase);

        Assert.True(await there.State.TryRefreshAsync(Token));
        Assert.Equal(MaintenancePhase.Announced, there.State.Phase);
        Assert.Null(there.State.NotePhase());

        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(MaintenancePhase.Full, there.State.NotePhase());
        Assert.Null(there.State.NotePhase());
        Assert.True(there.State.PausesRoutineWork);

        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(MaintenancePhase.None, there.State.NotePhase());
    }

    [Fact]
    public async Task The_worker_writes_down_what_the_clock_did_once_and_tells_the_pages()
    {
        await using var web = new MaintenanceProcess(_database, _clock, ProcessRole.Web);
        await using var worker = new MaintenanceProcess(_database, _clock, ProcessRole.Worker);
        await ScheduleAsync(web, TimeSpan.FromHours(1), endsAutomatically: true);
        await RoundAsync(worker);
        Assert.Equal(1, worker.Told);

        _clock.Advance(TimeSpan.FromHours(1));
        await RoundAsync(web);
        Assert.Null(Assert.Single(await web.WindowsAsync()).StartNotedAt);
        await RoundAsync(worker);
        await RoundAsync(worker);

        Assert.NotNull(Assert.Single(await web.WindowsAsync()).StartNotedAt);
        Assert.Equal(2, worker.Told);

        _clock.Advance(TimeSpan.FromHours(1));
        await RoundAsync(worker);
        await RoundAsync(worker);

        var window = Assert.Single(await web.WindowsAsync());
        Assert.Equal((false, MaintenanceOutcome.Completed, window.EndsAt), (window.IsOpen, window.Outcome, window.EndedAt));
        Assert.Equal(3, worker.Told);
        var trail = await web.TrailAsync();
        Assert.Equal([AuditActions.MaintenanceEnded, AuditActions.MaintenanceScheduled, AuditActions.MaintenanceStarted], trail.Select(static e => e.Action).Order(StringComparer.Ordinal));
        Assert.All(trail.Where(static e => e.Action != AuditActions.MaintenanceScheduled), static e => Assert.Null(e.UserId));
    }

    [Fact]
    public async Task The_watch_knows_the_maintenance_before_the_host_starts_any_service()
    {
        await using var before = new MaintenanceProcess(_database, _clock);
        await ScheduleAsync(before, startsIn: null, endsAutomatically: false);
        await using var after = new MaintenanceProcess(_database, _clock);

        await after.Watch.StartingAsync(Token);

        Assert.Equal(MaintenancePhase.Full, after.State.Phase);
        await after.Watch.RunRoundAsync(Token);
        Assert.Equal(0, after.Told);
    }

    /// <summary>
    /// One read and one round of a process's watch.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <returns>A task.</returns>
    private static async Task RoundAsync(MaintenanceProcess process)
    {
        await process.State.RefreshAsync(Token);
        await process.Watch.RunRoundAsync(Token);
    }

    /// <summary>
    /// Plans an hour of maintenance.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <param name="startsIn">How long until its start; nothing for at once.</param>
    /// <param name="endsAutomatically">Whether it ends by itself.</param>
    /// <returns>A task.</returns>
    private async Task ScheduleAsync(MaintenanceProcess process, TimeSpan? startsIn, bool endsAutomatically)
    {
        var start = _clock.GetUtcNow() + (startsIn ?? TimeSpan.Zero);
        var plan = new MaintenancePlan(MaintenanceMode.Full, startsIn is null ? null : start, start.AddHours(1), null, endsAutomatically, null, null);
        var scheduled = await process.AskAsync(a => a.ScheduleAsync(plan, MaintenanceProcess.AdministratorId, Token));
        Assert.True(scheduled.IsSuccess, scheduled.Error?.Message);
    }
}
