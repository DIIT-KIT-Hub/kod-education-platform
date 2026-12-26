using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The readiness is degraded while a stored file of a document is lost or changed and nobody acknowledged it. After a restart
/// the memory of the process is empty and its first round may take long, so the databases of the organizations it has not
/// finished yet are asked for the failures found before (at most once in <see cref="IntegrityAlerts.ReadingInterval"/>);
/// nothing is asked while <see cref="LongTermOptions.Enabled"/> is off.
/// </summary>
/// <param name="alerts">The failed checks.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the reading in an organization.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class IntegrityHealthCheck(
    IntegrityAlerts alerts,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<LongTermOptions> options,
    TimeProvider time,
    ILogger<IntegrityHealthCheck> logger) : IHealthCheck
{
    /// <summary>
    /// How many organizations are asked at once.
    /// </summary>
    private const int Parallelism = 4;

    /// <summary>
    /// How long the databases may take together: well within the time the whole readiness has.
    /// </summary>
    private static readonly TimeSpan ReadingLimit = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (options.Value.Enabled && alerts.BeginReading(time.GetUtcNow()))
        {
            await ReadAsync(cancellationToken);
        }

        return alerts.Total == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("A stored file of a document is lost or changed (documents.integrity-failed in the audit trail).");
    }

    /// <summary>
    /// Logs a reading that did not finish.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The failed checks of stored files could not be read from every database; the readiness tells what is known")]
    private static partial void LogUnread(ILogger logger, Exception exception);

    /// <summary>
    /// Reads the failures of the organizations no round of this process finished. One that does not answer keeps the count in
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
            await Parallel.ForEachAsync(
                organizations.Where(o => !alerts.IsChecked(o.Id)),
                new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = deadline.Token },
                async (organization, ct) =>
                {
                    var (isDone, open) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<DocumentIntegrity>().CountOpenAsync(ct), ct);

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
