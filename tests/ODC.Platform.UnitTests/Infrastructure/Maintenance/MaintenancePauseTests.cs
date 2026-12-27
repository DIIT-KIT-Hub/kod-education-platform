using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// The pause of the routine background work: none while the cabinet works, as long as the maintenance lasts otherwise.
/// </summary>
public sealed class MaintenancePauseTests : IDisposable
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The services (none is asked for: the state is shown, never read).
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection().BuildServiceProvider();

    /// <summary>
    /// The maintenance.
    /// </summary>
    private readonly MaintenanceState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenancePauseTests"/> class.
    /// </summary>
    public MaintenancePauseTests()
        => _state = new MaintenanceState(_services.GetRequiredService<IServiceScopeFactory>(), _clock, NullLogger<MaintenanceState>.Instance);

    /// <inheritdoc />
    public void Dispose()
    {
        _state.Dispose();
        _services.Dispose();
    }

    [Fact]
    public void Nothing_waits_while_the_cabinet_works_or_a_maintenance_is_only_announced()
    {
        var pause = Pause(spread: 120);

        Assert.True(pause.WaitAsync(TestContext.Current.CancellationToken).IsCompletedSuccessfully);

        Show(startsIn: TimeSpan.FromHours(1));
        Assert.Equal(MaintenancePhase.Announced, _state.Phase);
        Assert.False(pause.IsOn);
        Assert.True(pause.WaitAsync(TestContext.Current.CancellationToken).IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData(MaintenanceMode.ReadOnly)]
    [InlineData(MaintenanceMode.Full)]
    public async Task The_work_waits_until_the_maintenance_is_over(MaintenanceMode mode)
    {
        Show(TimeSpan.Zero, mode);
        var pause = Pause(spread: 0);

        var waiting = pause.WaitAsync(TestContext.Current.CancellationToken);
        for (var look = 0; look < 5; look++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
        }

        Assert.True(pause.IsOn);
        Assert.False(waiting.IsCompleted);

        _state.Show(MaintenanceSnapshot.None);
        await AdvanceUntilAsync(waiting);
    }

    [Fact]
    public async Task After_the_maintenance_the_work_goes_on_within_the_spread()
    {
        Show(TimeSpan.Zero);
        var waiting = Pause(spread: 120).WaitAsync(TestContext.Current.CancellationToken);

        _state.Show(MaintenanceSnapshot.None);
        var over = _clock.GetUtcNow();
        await AdvanceUntilAsync(waiting);

        // The next look (5 s), the longest spread and a step of this clock.
        Assert.InRange(_clock.GetUtcNow() - over, TimeSpan.Zero, TimeSpan.FromSeconds(150));
    }

    [Fact]
    public async Task A_stopping_process_does_not_wait()
    {
        Show(TimeSpan.Zero);
        using var stopping = new CancellationTokenSource();

        var waiting = Pause(spread: 0).WaitAsync(stopping.Token);
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    /// <summary>
    /// The pause with a spread.
    /// </summary>
    /// <param name="spread">The longest pause after a maintenance, in seconds.</param>
    /// <returns>The pause.</returns>
    private MaintenancePause Pause(int spread) => new(_state, Options.Create(new MaintenanceOptions { ResumeSpreadSeconds = spread }), _clock);

    /// <summary>
    /// Opens a window of two hours.
    /// </summary>
    /// <param name="startsIn">How long until its start.</param>
    /// <param name="mode">The mode.</param>
    private void Show(TimeSpan startsIn, MaintenanceMode mode = MaintenanceMode.Full)
    {
        var now = _clock.GetUtcNow();
        _state.Show(new MaintenanceSnapshot(new MaintenanceWindow(mode, now + startsIn, now + startsIn + TimeSpan.FromHours(2), now, false, null, null, null, now, TimeSpan.FromHours(72))));
    }

    /// <summary>
    /// Moves the clock second by second until a task completes: the code between two of its delays runs on other threads.
    /// </summary>
    /// <param name="waiting">The task.</param>
    /// <returns>A task.</returns>
    private async Task AdvanceUntilAsync(Task waiting)
    {
        for (var second = 0; second < 145 && !waiting.IsCompleted; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.WhenAny(waiting, Task.Delay(10, TestContext.Current.CancellationToken));
        }

        await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
