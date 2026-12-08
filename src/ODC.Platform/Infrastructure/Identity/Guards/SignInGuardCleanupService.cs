namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// Every ten minutes deletes the guards whose window and lock are over (<see cref="SignInGuardStore.CleanAsync"/>), so the
/// table holds only the addresses and devices with recent wrong passwords.
/// </summary>
/// <param name="store">The guards.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class SignInGuardCleanupService(
    SignInGuardStore store,
    TimeProvider timeProvider,
    ILogger<SignInGuardCleanupService> logger) : BackgroundService
{
    /// <summary>
    /// The cleanup period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            try
            {
                var deleted = await store.CleanAsync(stoppingToken);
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
    /// Logs the number of deleted guards.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of deleted guards.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Deleted {Count} sign-in guards that count nothing any more")]
    private static partial void LogCleaned(ILogger logger, int count);

    /// <summary>
    /// Logs a cleanup failure.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in guard cleanup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
