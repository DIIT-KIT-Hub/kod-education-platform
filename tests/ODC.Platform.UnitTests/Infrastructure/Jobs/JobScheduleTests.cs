using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Modules;
using ODC.Platform.UnitTests.Infrastructure.Broker;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// Which organization a worker looks into next and when: exports before imports, the organizations by turns, a new order
/// at once, and the pauses between the attempts of a job.
/// </summary>
public sealed class JobScheduleTests
{
    /// <summary>
    /// The lanes of a consumer that looks for exports first.
    /// </summary>
    private static readonly JobLane[] ExportsFirst = [JobLane.Exports, JobLane.Imports];

    /// <summary>
    /// The lane of the imports alone.
    /// </summary>
    private static readonly JobLane[] ImportsOnly = [JobLane.Imports];

    /// <summary>
    /// The lane of the consumer of the long exports.
    /// </summary>
    private static readonly JobLane[] LargeOnly = [JobLane.LargeExports];

    /// <summary>
    /// The first organization.
    /// </summary>
    private static readonly Guid One = new("00000000-0000-0000-0000-000000000001");

    /// <summary>
    /// The second organization.
    /// </summary>
    private static readonly Guid Two = new("00000000-0000-0000-0000-000000000002");

    /// <summary>
    /// How long a test waits for something that happens at once.
    /// </summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_lane_asked_for_comes_first_in_every_organization_and_then_the_other()
    {
        using var schedule = new JobSchedule(_time);
        schedule.Expect(One, JobLane.Imports, TimeSpan.Zero);
        schedule.Expect(Two, JobLane.Exports, TimeSpan.Zero);
        schedule.Expect(One, JobLane.Exports, TimeSpan.Zero);

        Assert.Equal((One, JobLane.Exports), schedule.Take(ExportsFirst));
        Assert.Equal((Two, JobLane.Exports), schedule.Take(ExportsFirst));
        Assert.Equal((One, JobLane.Imports), schedule.Take(ExportsFirst));
        Assert.Null(schedule.Take(ExportsFirst));
    }

    [Fact]
    public async Task A_long_export_due_neither_holds_nor_wakes_the_consumers_of_the_short_ones()
    {
        using var schedule = new JobSchedule(_time);
        schedule.Expect(One, JobLane.LargeExports, TimeSpan.Zero);

        // Its own consumer is busy: the others see nothing to do and sleep, instead of asking again and again.
        Assert.Null(schedule.Take(ExportsFirst));
        var waiting = schedule.WaitAsync(ExportsFirst, Token);
        Assert.False(waiting.IsCompleted);
        Assert.True(schedule.WaitAsync(LargeOnly, Token).IsCompletedSuccessfully);

        schedule.Expect(Two, JobLane.Exports, TimeSpan.Zero);
        await waiting.WaitAsync(Limit, Token);
        Assert.Equal((Two, JobLane.Exports), schedule.Take(ExportsFirst));
        Assert.Equal((One, JobLane.LargeExports), schedule.Take(LargeOnly));
    }

    [Fact]
    public async Task A_long_export_may_wait_for_another_as_long_as_one_may_take()
    {
        using var schedule = new JobSchedule(_time);
        var check = new JobHealthCheck(schedule, Options.Create(new JobOptions { MaxDuration = TimeSpan.FromHours(2) }));
        var context = new HealthCheckContext();
        schedule.Expect(One, JobLane.LargeExports, TimeSpan.Zero);

        _time.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(context, Token)).Status);
        _time.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(context, Token)).Status);
    }

    [Fact]
    public void Organizations_are_served_by_turns()
    {
        using var schedule = new JobSchedule(_time);
        List<Guid> served = [];
        for (var i = 0; i < 4; i++)
        {
            // Both have always one more to do.
            schedule.Expect(One, JobLane.Exports, TimeSpan.Zero);
            schedule.Expect(Two, JobLane.Exports, TimeSpan.Zero);
            served.Add(schedule.Take(ExportsFirst)!.Value.Organization);
        }

        Assert.Equal([One, Two, One, Two], served);
    }

    [Fact]
    public void What_is_not_due_yet_waits_and_the_earlier_moment_counts()
    {
        using var schedule = new JobSchedule(_time);
        schedule.Expect(One, JobLane.Exports, TimeSpan.FromMinutes(2));
        schedule.Expect(One, JobLane.Exports, TimeSpan.FromMinutes(10));
        Assert.Null(schedule.Take(ExportsFirst));

        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal((One, JobLane.Exports), schedule.Take(ExportsFirst));
        Assert.Null(schedule.Take(ExportsFirst));
    }

    [Fact]
    public async Task A_consumer_waits_for_the_next_due_moment()
    {
        using var schedule = new JobSchedule(_time);
        schedule.Expect(One, JobLane.Exports, TimeSpan.FromMinutes(2));
        var waiting = schedule.WaitAsync(ExportsFirst, Token);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.False(waiting.IsCompleted);
        _time.Advance(TimeSpan.FromMinutes(1));
        await waiting.WaitAsync(Limit, Token);

        // What is due already is not waited for.
        Assert.True(schedule.WaitAsync(ExportsFirst, Token).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_consumer_with_nothing_to_do_wakes_with_an_order_or_after_a_while()
    {
        using var schedule = new JobSchedule(_time);
        var byOrder = schedule.WaitAsync(ExportsFirst, Token);
        Assert.False(byOrder.IsCompleted);
        schedule.Request(One);
        await byOrder.WaitAsync(Limit, Token);
        Assert.NotNull(schedule.Take(ExportsFirst));
        Assert.NotNull(schedule.Take(ImportsOnly));

        var byTime = schedule.WaitAsync(ExportsFirst, Token);
        _time.Advance(TimeSpan.FromMinutes(5));
        await byTime.WaitAsync(Limit, Token);
    }

    [Fact]
    public async Task A_stop_ends_the_waiting()
    {
        using var schedule = new JobSchedule(_time);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = schedule.WaitAsync(ExportsFirst, stopping.Token);

        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Limit, Token));
    }

    [Fact]
    public void An_order_taken_by_a_web_process_is_heard_by_the_worker()
    {
        var (told, heard) = (new RecordedSignals(), new RecordedSignals());
        using var web = new JobSchedule(_time, told, new FixedRole(ProcessRole.Web));
        using var worker = new JobSchedule(_time, heard, new FixedRole(ProcessRole.Worker));

        web.Request(One);
        var (name, ids) = Assert.Single(told.Published);
        heard.Hear(name, ids);

        // The web process does nothing itself and remembers nothing.
        Assert.Equal(SignalNames.JobDue, name);
        Assert.Null(web.Take(ExportsFirst));
        Assert.Equal(TimeSpan.Zero, web.FindDelay(ExportsFirst));
        Assert.Equal(0, told.Listeners);
        Assert.Equal((One, JobLane.Exports), worker.Take(ExportsFirst));
        Assert.Equal((One, JobLane.Imports), worker.Take(ExportsFirst));
    }

    [Fact]
    public void A_worker_that_stopped_hears_nothing()
    {
        var signals = new RecordedSignals();
        using (new JobSchedule(_time, signals, new FixedRole(ProcessRole.Worker)))
        {
            Assert.Equal(1, signals.Listeners);
        }

        Assert.Equal(0, signals.Listeners);
    }

    [Fact]
    public async Task A_job_nobody_takes_for_a_quarter_of_an_hour_degrades_the_readiness()
    {
        using var schedule = new JobSchedule(_time);
        var check = new JobHealthCheck(schedule, Options.Create(new JobOptions()));
        var context = new HealthCheckContext();
        schedule.Expect(One, JobLane.Exports, TimeSpan.FromMinutes(1));
        _time.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(context, Token)).Status);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(context, Token)).Status);

        Assert.NotNull(schedule.Take(ExportsFirst));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(context, Token)).Status);
    }

    [Fact]
    public void The_pauses_grow_and_the_waits_for_a_service_have_an_end()
    {
        Assert.Equal([30, 120, 480], Enumerable.Range(1, 3).Select(static attempt => (int)JobFailures.PauseAfter(attempt).TotalSeconds));
        Assert.Equal([15, 30, 60, 120, 240, 300, 300], Enumerable.Range(0, 7).Select(static times => (int)JobFailures.WaitAfter(times, null).TotalSeconds));
        Assert.Equal(TimeSpan.FromMinutes(5), JobFailures.WaitAfter(10_000, null));

        // A service that names a longer pause is believed, one that names a shorter one is not asked more often.
        Assert.Equal(TimeSpan.FromMinutes(20), JobFailures.WaitAfter(0, TimeSpan.FromMinutes(20)));
        Assert.Equal(TimeSpan.FromSeconds(15), JobFailures.WaitAfter(0, TimeSpan.FromSeconds(1)));
    }

    [Theory]
    [InlineData(ErrorType.Unavailable, true)]
    [InlineData(ErrorType.TooManyRequests, true)]
    [InlineData(ErrorType.Validation, false)]
    [InlineData(ErrorType.Forbidden, false)]
    [InlineData(ErrorType.NotFound, false)]
    [InlineData(ErrorType.Conflict, false)]
    public void Only_a_service_that_is_away_or_busy_is_waited_for(ErrorType type, bool passes)
        => Assert.Equal(passes, JobFailures.IsPassing(new Error("code", "message", type)));
}
