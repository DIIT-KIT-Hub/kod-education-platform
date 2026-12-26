using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Prepares the organizations the start of this process put off because another operation held their lifecycle lock (review
/// R4-Y04), and looks again at those whose preparation failed here: they may have been repaired since, by this process or
/// another one. Which ones is known only to this process (<see cref="OrganizationSchema"/>), and only it can end their 503
/// here, so the service runs in every process, unlike the creations and deletions
/// (<see cref="OrganizationCreationService"/>), whose state is in the registry.
/// </summary>
/// <param name="scopeFactory">Creates the scope of a round.</param>
/// <param name="schema">What this process put off.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="signals">The signals between the processes (none in a process alone).</param>
internal sealed partial class DeferredOrganizationsService(IServiceScopeFactory scopeFactory, OrganizationSchema schema, TimeProvider time, ILogger<DeferredOrganizationsService> logger, ISignals? signals = null) : BackgroundService
{
    /// <summary>
    /// The pause between two rounds.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The pause after the first check of a failed organization that failed again; it doubles up to
    /// <see cref="LongestPause"/>.
    /// </summary>
    public static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest pause between two checks of a failed organization.
    /// </summary>
    public static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(15);

    /// <summary>
    /// When each organization that failed its last check is looked at again, and how many checks it failed.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Next, int Failures)> _pauses = new();

    /// <summary>
    /// Whether another process changed the registry since the last round (1: yes): the pauses are over then.
    /// </summary>
    private int _registryChanged;

    /// <summary>
    /// Prepares each organization whose lock is free now, so it serves again; a failure is logged and leaves it unavailable,
    /// like a failure at the start.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were prepared.</returns>
    public async Task<int> PrepareDeferredAsync(CancellationToken cancellationToken)
    {
        if (schema.GetDeferredOrganizations().Count == 0)
        {
            return 0;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().PrepareDeferredAsync(cancellationToken);
    }

    /// <summary>
    /// Looks again at the organizations this process marked failed whose pause is over, so that one repaired elsewhere
    /// serves here too. A failure of the check makes its pause longer.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RecheckFailedAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _registryChanged, 0) == 1)
        {
            _pauses.Clear();
        }

        var now = time.GetUtcNow();
        var due = schema.GetFailedOrganizations().Where(id => !_pauses.TryGetValue(id, out var pause) || pause.Next <= now).ToList();
        if (due.Count == 0)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var failed = await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RecheckFailedAsync(due, cancellationToken);
        foreach (var id in due)
        {
            if (failed.Contains(id))
            {
                var failures = _pauses.GetValueOrDefault(id).Failures;
                _pauses[id] = (time.GetUtcNow() + Backoff.Doubling(FirstPause, failures, LongestPause), failures + 1);
            }
            else
            {
                _pauses.TryRemove(id, out _);
            }
        }
    }

    /// <summary>
    /// Ends the pauses: another process says that the registry changed (a hint; the next round reads what is so).
    /// </summary>
    internal void EndPauses() => Interlocked.Exchange(ref _registryChanged, 1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var subscription = signals?.Subscribe(SignalNames.RegistryChanged, _ => EndPauses());
        using var timer = new PeriodicTimer(Period, time);
        do
        {
            try
            {
                _ = await PrepareDeferredAsync(stoppingToken);
                await RecheckFailedAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogRoundFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs that a round failed (the master database did not answer); the next one tries again.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Preparing the organizations that are put off or failed was cut off; the next round tries again")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
