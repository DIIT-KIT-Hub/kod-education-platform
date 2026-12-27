using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Realtime;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Keeps the maintenance this process knows current (ADR 0011): it reads the open window at the start, before any other
/// hosted service or the listener starts, then every <see cref="MaintenanceOptions.Refresh"/> and whenever a signal says
/// that it changed. A process that does the background work also writes down what the clock did (<see cref="MaintenanceSettlement"/>) and tells the
/// open pages of every change it sees, those of the operator's command among them.
/// </summary>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="scopes">Creates the scope of the settlement.</param>
/// <param name="role">What this process does.</param>
/// <param name="options">The settings.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="metrics">The cabinet's metrics.</param>
/// <param name="logger">The logger.</param>
/// <param name="live">Tells the open pages (nobody in a container without them).</param>
internal sealed partial class MaintenanceWatchService(
    MaintenanceState state,
    IServiceScopeFactory scopes,
    IProcessRole role,
    IOptions<MaintenanceOptions> options,
    TimeProvider timeProvider,
    OdcMetrics metrics,
    ILogger<MaintenanceWatchService> logger,
    ILiveMessages? live = null) : BackgroundService, IHostedLifecycleService
{
    /// <summary>
    /// What the pages were last told of: the phase, the window and its revision.
    /// </summary>
    private (MaintenancePhase Phase, Guid? Window, int Revision) _told;

    /// <inheritdoc />
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        metrics.ObserveMaintenancePhase(() => (int)state.Phase);

        // The host awaits this of every service before it starts the first one, whatever their order: a process started in the
        // middle of a maintenance is closed from its first request, and no routine work slips in.
        await state.TryRefreshAsync(cancellationToken);
        _told = Look();
    }

    /// <inheritdoc />
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// One look at the maintenance as it was just read.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal async Task RunRoundAsync(CancellationToken cancellationToken)
    {
        if (role.RunsBackgroundWork
            && state.Snapshot.WindowId is not null
            && await MaintenanceSettlement.SettleAsync(scopes, timeProvider, cancellationToken))
        {
            await state.ChangedAsync(cancellationToken);
        }

        state.NotePhase();
        var now = Look();
        if (now == _told)
        {
            return;
        }

        _told = now;
        if (role.RunsBackgroundWork)
        {
            live?.SendToEveryone(MaintenanceAdministration.LiveMethod);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await TryRunRoundAsync(stoppingToken);
                await state.WaitForRoundAsync(options.Value.Refresh, stoppingToken);
                await state.TryRefreshAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The process is stopping.
        }
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Maintenance: a round of the watch failed; the next one tries again")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Runs a round; a failure waits for the next one.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task TryRunRoundAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RunRoundAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogRoundFailed(logger, exception);
        }
    }

    /// <summary>
    /// What the pages would show now.
    /// </summary>
    /// <returns>The phase, the window and its revision.</returns>
    private (MaintenancePhase Phase, Guid? Window, int Revision) Look()
    {
        var snapshot = state.Snapshot;
        var phase = snapshot.PhaseAt(timeProvider.GetUtcNow());
        return (phase, snapshot.WindowId, snapshot.Revision);
    }
}
