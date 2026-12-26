using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// At the start and every six hours deletes the stored files of the signing tool no row names, in every ready organization
/// (<see cref="SignedFileOrphans"/>). They are nobody's: a log line and a metric tell of them, never the audit trail. An
/// organization that fails is logged and left for the next round.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="metrics">Counts the deleted files.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SignedFileOrphanService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    OdcMetrics metrics,
    TimeProvider timeProvider,
    ILogger<SignedFileOrphanService> logger) : BackgroundService
{
    /// <summary>
    /// The sweep period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(6);

    /// <summary>
    /// Sweeps every ready organization once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var deleted = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, count) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<SignedFileOrphans>().SweepAsync(cancellationToken),
                cancellationToken);
            if (done && count > 0)
            {
                LogDeleted(logger, count, organization.Code);
                metrics.RecordOrphans(SignedFileCleanup.Category, count);
                deleted += count;
            }
        }

        return deleted;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs the files deleted in an organization.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    /// <param name="organization">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} stored files of the signing tool that no row named in organization {Organization}")]
    private static partial void LogDeleted(ILogger logger, int count, string organization);

    /// <summary>
    /// Logs a failed sweep.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sweep of the signing tool's files without a row failed; the next one tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
