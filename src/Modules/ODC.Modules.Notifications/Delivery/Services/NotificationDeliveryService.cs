using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Every <see cref="Period"/> makes the due immediate deliveries of every ready organization
/// (<see cref="NotificationDeliveries"/>), each in a scope of its own: one organization that does not answer keeps the others
/// waiting for nothing. A round costs an organization one read of a small partial index.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class NotificationDeliveryService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<NotificationDeliveryService> logger) : BackgroundService
{
    /// <summary>
    /// How often the due deliveries are made.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Makes the due deliveries of every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were sent.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, sent) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<NotificationDeliveries>().RunAsync(cancellationToken),
                cancellationToken);
            total += done ? sent : 0;
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                var sent = await RunOnceAsync(stoppingToken);
                if (sent > 0)
                {
                    LogSent(logger, sent);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
    }

    /// <summary>
    /// Logs the number of deliveries made.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Delivered {Count} notifications outside the cabinet")]
    private static partial void LogSent(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivering the notifications failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
