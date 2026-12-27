using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Every <see cref="Period"/> sends the daily digests whose hour has come (<see cref="NotificationDigests"/>): a server that was
/// down at that hour sends them when it is back the same day. It also deletes the old records of the immediate e-mails and
/// of the messages of the other channels.
/// </summary>
/// <param name="scopes">Creates the scope of a round.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class NotificationDigestService(IServiceScopeFactory scopes, MaintenancePause pause, TimeProvider time, ILogger<NotificationDigestService> logger) : BackgroundService
{
    /// <summary>
    /// How often the digests are looked for.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long the records of the immediate e-mails are kept: longer than an immediate delivery may wait
    /// (<see cref="NotificationDeliveries.LongestWait"/>) and than any interval of the limits.
    /// </summary>
    internal static readonly TimeSpan EmailsKept = TimeSpan.FromDays(2);

    /// <summary>
    /// Sends the due digests and deletes the old records.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many digests were sent.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var old = time.GetUtcNow() - EmailsKept;
        await master.SentNotificationEmails.Where(e => e.QueuedAt < old).OrderBy(static e => e.QueuedAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        await master.SentChannelMessages.Where(m => m.SentAt < old).OrderBy(static m => m.SentAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        return await scope.ServiceProvider.GetRequiredService<NotificationDigests>().RunAsync(cancellationToken);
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
    /// Logs the number of digests sent.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Queued {Count} digests of notifications")]
    private static partial void LogSent(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending the digests of notifications failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
