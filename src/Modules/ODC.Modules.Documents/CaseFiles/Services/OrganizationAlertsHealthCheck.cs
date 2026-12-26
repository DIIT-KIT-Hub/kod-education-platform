using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The readiness is degraded while something of any organization waits for attention. The memory of a process is empty after a
/// restart, and in one that does not run the work it stays so: the databases of the organizations no round of this process
/// finished are asked for what they remember, at most once in <see cref="OrganizationAlerts.ReadingInterval"/>.
/// </summary>
/// <param name="alerts">The counts of this process.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the reading in an organization.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal abstract partial class OrganizationAlertsHealthCheck(
    OrganizationAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    TimeProvider time,
    ILogger logger) : IHealthCheck
{
    /// <summary>
    /// How many organizations are asked at once.
    /// </summary>
    private const int Parallelism = 4;

    /// <summary>
    /// How long the databases may take together: well within the time the whole readiness has.
    /// </summary>
    private static readonly TimeSpan ReadingLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets a value indicating whether the work is on: nothing is asked while it is off.
    /// </summary>
    protected abstract bool IsEnabled { get; }

    /// <summary>
    /// Gets what the readiness says while there is something.
    /// </summary>
    protected abstract string Problem { get; }

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (IsEnabled && alerts.BeginReading(time.GetUtcNow()))
        {
            await ReadAsync(cancellationToken);
        }

        return alerts.Total == 0 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded(Problem);
    }

    /// <summary>
    /// Counts what waits in one organization.
    /// </summary>
    /// <param name="services">The services of a scope with the organization entered.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    protected abstract Task<int> CountAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>
    /// Logs a reading that did not finish.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "What waits for attention could not be read from every database; the readiness tells what is known")]
    private static partial void LogUnread(ILogger logger, Exception exception);

    /// <summary>
    /// Reads the counts of the organizations no round of this process finished. One that does not answer keeps the count in
    /// memory: its silence is told by the check of the databases, not by this one.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the databases answered or the time is up.</returns>
    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(ReadingLimit);
        try
        {
            var organizations = await registry.GetAllAsync(deadline.Token);
            alerts.Keep(organizations.Select(static o => o.Id).ToHashSet());
            await Parallel.ForEachAsync(
                organizations.Where(o => !alerts.IsChecked(o.Id)),
                new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = deadline.Token },
                async (organization, ct) =>
                {
                    var (isDone, open) = await scopes.TryRunAsync(organization, services => CountAsync(services, ct), ct);

                    // A round that finished meanwhile knows better.
                    if (isDone && !alerts.IsChecked(organization.Id))
                    {
                        alerts.Set(organization.Id, open);
                    }
                });
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnread(logger, exception);
        }
    }
}
