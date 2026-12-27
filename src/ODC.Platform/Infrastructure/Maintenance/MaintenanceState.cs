using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The maintenance of the cabinet as this process knows it (ADR 0011): the open window of the master database, kept in
/// memory so that no request asks the database. It is read at the start, after a change made here
/// (<see cref="ChangedAsync"/>), when another process says something changed (the signal
/// <see cref="SignalNames.MaintenanceChanged"/>, a hint) and in the round of <see cref="MaintenanceWatchService"/>, which
/// catches a lost signal and what the operator's command wrote. A read that fails keeps the last answer: a master that
/// does not answer never opens a closed cabinet nor closes an open one.
/// </summary>
public sealed partial class MaintenanceState : IDisposable
{
    /// <summary>
    /// Creates the scope of the master database.
    /// </summary>
    private readonly IServiceScopeFactory _scopes;

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<MaintenanceState> _logger;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The signals of the other processes, or none.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// Serializes the reads, so a later read always answers later.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Wakes the round before its time.
    /// </summary>
    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>
    /// Guards <see cref="_noted"/>.
    /// </summary>
    private readonly Lock _noting = new();

    /// <summary>
    /// The last read.
    /// </summary>
    private volatile MaintenanceSnapshot _snapshot = MaintenanceSnapshot.None;

    /// <summary>
    /// The phase the log was last told of.
    /// </summary>
    private MaintenancePhase _noted = MaintenancePhase.None;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceState"/> class.
    /// </summary>
    /// <param name="scopes">Creates the scope of the master database.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public MaintenanceState(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<MaintenanceState> logger, ISignals? signals = null)
    {
        _scopes = scopes;
        _time = timeProvider;
        _logger = logger;
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.MaintenanceChanged, _ => Wake());
    }

    /// <summary>
    /// Gets the open window as it was last read.
    /// </summary>
    public MaintenanceSnapshot Snapshot => _snapshot;

    /// <summary>
    /// Gets where the cabinet stands now.
    /// </summary>
    public MaintenancePhase Phase => _snapshot.PhaseAt(_time.GetUtcNow());

    /// <summary>
    /// Gets a value indicating whether the routine background work waits: the cabinet is read-only or closed.
    /// </summary>
    public bool PausesRoutineWork => Phase is MaintenancePhase.ReadOnly or MaintenancePhase.Full;

    /// <summary>
    /// Reads the open window from the master database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var window = await master.MaintenanceWindows.AsNoTracking().SingleOrDefaultAsync(static w => w.IsOpen, cancellationToken);
            Show(new MaintenanceSnapshot(window));
        }
        finally
        {
            _gate.Release();
        }

        NotePhase();
    }

    /// <summary>
    /// Reads the open window without failing: what cannot be read now is read at the next round, and the last answer
    /// stands meanwhile.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the window was read.</returns>
    public async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RefreshAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogNotRead(_logger, exception);
            NotePhase();
            return false;
        }
    }

    /// <summary>
    /// Takes a change this process just saved: reads the window again and tells the other processes to do so.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ChangedAsync(CancellationToken cancellationToken)
    {
        await TryRefreshAsync(cancellationToken);
        _signals?.Publish(SignalNames.MaintenanceChanged);
    }

    /// <summary>
    /// Waits for the next round: its time, or a signal that something changed.
    /// </summary>
    /// <param name="period">The time between two rounds.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the next round is due.</returns>
    public Task WaitForRoundAsync(TimeSpan period, CancellationToken cancellationToken) => _wake.WaitAsync(period, cancellationToken);

    /// <summary>
    /// Tells the log when the phase is another one than at the last call: a read brought a change, or the clock passed
    /// a planned start or end.
    /// </summary>
    /// <returns>The new phase when it changed, else nothing.</returns>
    public MaintenancePhase? NotePhase()
    {
        var snapshot = _snapshot;
        var now = _time.GetUtcNow();
        var phase = snapshot.PhaseAt(now);
        lock (_noting)
        {
            if (phase == _noted)
            {
                return null;
            }

            _noted = phase;
        }

        if (phase == MaintenancePhase.None)
        {
            LogOver(_logger);
        }
        else
        {
            LogPhase(_logger, phase, snapshot.StartsAt, snapshot.EndsAt);
        }

        return phase;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _subscription?.Dispose();
        _gate.Dispose();
        _wake.Dispose();
    }

    /// <summary>
    /// Takes what a read found. The tests of the gate set a state by it without a database.
    /// </summary>
    /// <param name="snapshot">The open window, or none.</param>
    internal void Show(MaintenanceSnapshot snapshot) => _snapshot = snapshot;

    /// <summary>
    /// Logs the phase the cabinet entered.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="phase">The phase.</param>
    /// <param name="startsAt">The planned start.</param>
    /// <param name="endsAt">The planned end.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Maintenance: the cabinet is now {Phase} (planned from {StartsAt:u} to {EndsAt:u})")]
    private static partial void LogPhase(ILogger logger, MaintenancePhase phase, DateTimeOffset startsAt, DateTimeOffset endsAt);

    /// <summary>
    /// Logs that no maintenance is on any more.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Maintenance: none; the cabinet works as usual")]
    private static partial void LogOver(ILogger logger);

    /// <summary>
    /// Logs a read of the open window that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Maintenance: the open window could not be read; the last known state stands until the next round")]
    private static partial void LogNotRead(ILogger logger, Exception exception);

    /// <summary>
    /// Asks for a round at once.
    /// </summary>
    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // A round is already asked for.
        }
        catch (ObjectDisposedException)
        {
            // The process is stopping.
        }
    }
}
