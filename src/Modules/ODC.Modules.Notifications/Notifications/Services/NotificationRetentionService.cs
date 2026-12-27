using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// At the start and every <see cref="Period"/> deletes the notifications past their retention (<see cref="NotificationRetentionOptions"/>)
/// in every ready organization, each in a scope of its own: an organization that is behind or fails is left out until
/// the next round. Notifications are not audited (they follow from audited changes), so the deletion leaves no entry.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="options">The retention.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class NotificationRetentionService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<NotificationRetentionOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<NotificationRetentionService> logger) : BackgroundService
{
    /// <summary>
    /// How often the old notifications are deleted.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromHours(6);

    /// <summary>
    /// Deletes the notifications of an organization past their retention.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="retention">The retention.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of deleted notifications.</returns>
    internal static async Task<int> PruneAsync(OrganizationDbContext db, NotificationRetentionOptions retention, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var deleted = 0;
        if (retention.ReadDays > 0)
        {
            var read = now.AddDays(-retention.ReadDays);
            deleted += await db.Set<Notification>().Where(n => n.ReadAt != null && n.ReadAt < read).OrderBy(static n => n.ReadAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        }

        if (retention.UnreadDays > 0)
        {
            var unread = now.AddDays(-retention.UnreadDays);
            deleted += await db.Set<Notification>().Where(n => n.ReadAt == null && n.CreatedAt < unread).OrderBy(static n => n.CreatedAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);
        }

        return deleted;
    }

    /// <summary>
    /// Deletes the old notifications of every ready organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of deleted notifications.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var retention = options.Value;
        if (retention.ReadDays == 0 && retention.UnreadDays == 0)
        {
            return 0;
        }

        var now = time.GetUtcNow();
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, deleted) = await scopes.TryRunAsync(
                organization,
                services => PruneAsync(services.GetRequiredService<OrganizationDbContext>(), retention, now, cancellationToken),
                cancellationToken);
            if (done)
            {
                total += deleted;
            }
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The first round runs at the start (review R4-Q07): a server restarted more often than every six hours never
        // deleted anything.
        using var timer = new PeriodicTimer(Period, time);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                var deleted = await RunOnceAsync(stoppingToken);
                if (deleted > 0)
                {
                    LogPruned(logger, deleted);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs the number of deleted notifications.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of deleted notifications.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} notifications past their retention")]
    private static partial void LogPruned(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Deleting the old notifications failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
