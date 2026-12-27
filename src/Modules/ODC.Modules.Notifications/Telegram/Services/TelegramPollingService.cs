using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Platform.Infrastructure.Maintenance;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Reads the commands of the bot for as long as the server runs. Without a bot it ends at once and nothing contacts Telegram.
/// </summary>
/// <param name="polling">Reads a batch.</param>
/// <param name="options">The bot.</param>
/// <param name="maintenance">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TelegramPollingService(TelegramPolling polling, IOptions<TelegramOptions> options, MaintenancePause maintenance, TimeProvider time, ILogger<TelegramPollingService> logger) : BackgroundService
{
    /// <summary>
    /// The pause after another server had the turn.
    /// </summary>
    private static readonly TimeSpan TurnPause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The first pause after a failure; every next one is twice as long.
    /// </summary>
    private static readonly TimeSpan FailurePause = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The longest pause after a failure.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        var pause = FailurePause;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await maintenance.WaitAsync(stoppingToken);
                switch (await RunAsync(stoppingToken))
                {
                    case TelegramRound.Done:
                        pause = FailurePause;
                        break;
                    case TelegramRound.NotMine:
                        await Task.Delay(TurnPause, time, stoppingToken);
                        break;
                    default:
                        await Task.Delay(pause, time, stoppingToken);
                        pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
                        break;
                }
            }
        }
        finally
        {
            await GiveBackAsync();
        }
    }

    /// <summary>
    /// Logs a round the database failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the commands of the Telegram bot failed; it is tried again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Makes one round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<TelegramRound> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await polling.RunOnceAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception);
            return TelegramRound.Failed;
        }
    }

    /// <summary>
    /// Gives the turn back; a failure costs nothing but the rest of the lease.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task GiveBackAsync()
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5), time);
            await polling.GiveBackAsync(limit.Token);
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception);
        }
    }
}
