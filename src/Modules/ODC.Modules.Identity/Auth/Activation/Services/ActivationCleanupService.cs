using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Identity.Auth.Activation.Services;

/// <summary>
/// Every hour deletes the activation code requests older than a day: they count for the hourly limit of an address and
/// are kept no longer than that.
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ActivationCleanupService(
    IServiceScopeFactory scopeFactory,
    MaintenancePause pause,
    TimeProvider timeProvider,
    ILogger<ActivationCleanupService> logger) : BackgroundService
{
    /// <summary>
    /// The cleanup period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a request is kept.
    /// </summary>
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    /// <summary>
    /// Deletes the requests older than <see cref="Retention"/>.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of deleted requests.</returns>
    internal static Task<int> CleanAsync(MasterDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cutoff = now - Retention;
        return db.Set<ActivationChallenge>().Where(c => c.CreatedAt <= cutoff).ExecuteDeleteAsync(cancellationToken);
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
                await using var scope = scopeFactory.CreateAsyncScope();
                var deleted = await CleanAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), timeProvider.GetUtcNow(), stoppingToken);
                if (deleted > 0)
                {
                    LogCleaned(logger, deleted);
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
    /// Logs the number of deleted requests.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of deleted requests.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired activation code requests")]
    private static partial void LogCleaned(ILogger logger, int count);

    /// <summary>
    /// Logs a cleanup failure.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Activation code request cleanup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
