using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Prepares the organizations the start of this process put off because another operation held their lifecycle lock (review
/// R4-Y04). Which ones is known only to this process (<see cref="OrganizationSchema"/>), and only it can end their 503
/// here, so the service runs in every process, unlike the creations and deletions
/// (<see cref="OrganizationCreationService"/>), whose state is in the registry.
/// </summary>
/// <param name="scopeFactory">Creates the scope of a round.</param>
/// <param name="schema">What this process put off.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DeferredOrganizationsService(IServiceScopeFactory scopeFactory, OrganizationSchema schema, TimeProvider time, ILogger<DeferredOrganizationsService> logger) : BackgroundService
{
    /// <summary>
    /// The pause between two rounds.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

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

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        do
        {
            try
            {
                _ = await PrepareDeferredAsync(stoppingToken);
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
    [LoggerMessage(Level = LogLevel.Error, Message = "Preparing the organizations the start put off failed; the next round tries again")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
