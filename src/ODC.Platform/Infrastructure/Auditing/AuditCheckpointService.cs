using Microsoft.Extensions.Options;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// Verifies the chains of every trail in the background (<see cref="AuditTrails.VerifyDueAsync"/>): whole at the first round and
/// <see cref="AuditChainOptions.VerificationInterval"/> after the last whole verification that came to its end, from the newest checkpoint every
/// <see cref="AuditChainOptions.CheckpointInterval"/>, each round sealing the head of every whole chain. Several servers
/// may do the same work: a checkpoint more costs nothing.
/// </summary>
/// <param name="trails">The chains of the trails.</param>
/// <param name="options">The intervals.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class AuditCheckpointService(
    AuditTrails trails,
    IOptions<AuditChainOptions> options,
    TimeProvider timeProvider,
    ILogger<AuditCheckpointService> logger) : BackgroundService
{
    /// <summary>
    /// How long the first round waits after the start (the start prepares the databases first).
    /// </summary>
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        try
        {
            await Task.Delay(FirstDelay, timeProvider, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await trails.VerifyDueAsync(settings.VerificationInterval, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    LogRoundFailed(logger, exception);
                }

                await Task.Delay(settings.CheckpointInterval, timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops.
        }
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The verification of the audit chains failed")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
