using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// Every hour deletes the offered files nobody decided on in time in every ready organization
/// (<see cref="DealRoomOfferExpiry.SweepAsync"/>). An organization that fails is logged and left for the next hour.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DealRoomOfferExpiryService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    MaintenancePause pause,
    TimeProvider timeProvider,
    ILogger<DealRoomOfferExpiryService> logger) : BackgroundService
{
    /// <summary>
    /// The sweep period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            await pause.WaitAsync(stoppingToken);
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
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} offered files nobody decided on in time in organization {Organization}")]
    private static partial void LogDeleted(ILogger logger, int count, string organization);

    /// <summary>
    /// Logs a failed sweep.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Deleting the offered files nobody decided on in time failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Sweeps every ready organization once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, count) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<DealRoomOfferExpiry>().SweepAsync(cancellationToken),
                cancellationToken);
            if (done && count > 0)
            {
                LogDeleted(logger, count, organization.Code);
            }
        }
    }
}
