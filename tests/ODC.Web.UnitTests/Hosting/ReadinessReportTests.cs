using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Modules;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The readiness (audit RATE-03): anybody may ask it, so its checks run once in some seconds, for one request at a time.
/// </summary>
public sealed class ReadinessReportTests : IAsyncDisposable
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new();

    /// <summary>
    /// The services with the checks.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// Holds the check back until the test lets it go.
    /// </summary>
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The answer of the check.
    /// </summary>
    private HealthStatus _status = HealthStatus.Healthy;

    /// <summary>
    /// How often the check ran.
    /// </summary>
    private int _runs;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadinessReportTests"/> class.
    /// </summary>
    public ReadinessReportTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks()
            .AddAsyncCheck(
                "slow",
                async () =>
                {
                    Interlocked.Increment(ref _runs);
                    await _gate.Task;
                    return new HealthCheckResult(_status);
                },
                [HealthCheckTags.Ready])
            .AddCheck("other", () => HealthCheckResult.Unhealthy());
        _services = services.BuildServiceProvider();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services.DisposeAsync();

    [Fact]
    public async Task Many_requests_at_once_run_the_checks_once_and_the_answer_is_kept_for_some_seconds()
    {
        var token = TestContext.Current.CancellationToken;
        using var report = new ReadinessReport(_services.GetRequiredService<HealthCheckService>(), _clock);

        var asked = Enumerable.Range(0, 20).Select(_ => report.GetAsync(token)).ToList();
        _gate.SetResult();
        Assert.All(await Task.WhenAll(asked), static status => Assert.Equal(HealthStatus.Healthy, status));
        Assert.Equal(1, _runs);

        _status = HealthStatus.Unhealthy;
        _clock.Advance(ReadinessReport.Kept - TimeSpan.FromMilliseconds(1));
        Assert.Equal(HealthStatus.Healthy, await report.GetAsync(token));
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(HealthStatus.Unhealthy, await report.GetAsync(token));
        Assert.Equal(2, _runs);
    }

    [Fact]
    public async Task A_request_that_goes_away_does_not_stop_the_checks_of_the_others()
    {
        using var report = new ReadinessReport(_services.GetRequiredService<HealthCheckService>(), _clock);
        using var gone = new CancellationTokenSource();

        var first = report.GetAsync(gone.Token);
        var second = report.GetAsync(TestContext.Current.CancellationToken);
        await gone.CancelAsync();
        _gate.SetResult();

        Assert.Equal(HealthStatus.Healthy, await first);
        Assert.Equal(HealthStatus.Healthy, await second);
        Assert.Equal(1, _runs);
    }
}
