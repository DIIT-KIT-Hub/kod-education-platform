using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Every hour erases the applicants whose time came in every ready organization (<see cref="AppealRetention.SweepAsync"/>).
/// An organization that fails is logged and left for the next hour.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class AppealRetentionService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    MaintenancePause pause,
    TimeProvider timeProvider,
    ILogger<AppealRetentionService> logger) : BackgroundService
{
    /// <summary>
    /// The sweep period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    /// <summary>
    /// Sweeps every ready organization once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many applicants were erased.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var erased = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, count) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<AppealRetention>().SweepAsync(cancellationToken),
                cancellationToken);
            if (done && count > 0)
            {
                LogErased(logger, count, organization.Code);
                erased += count;
            }
        }

        return erased;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                _ = await SweepAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs the applicants erased in an organization.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    /// <param name="organization">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Erased the applicants of {Count} appeals of organization {Organization}")]
    private static partial void LogErased(ILogger logger, int count, string organization);

    /// <summary>
    /// Logs a failed sweep.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Erasing the applicants of old appeals failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
