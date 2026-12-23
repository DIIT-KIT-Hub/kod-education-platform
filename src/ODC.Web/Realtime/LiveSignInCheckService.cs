using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Web.Realtime;

/// <summary>
/// Closes the live connections of this server whose sign-in no longer stands (review PIPE-04): one ended on another server,
/// or over by its idle timeout or absolute lifetime. What ends on this server closes at once
/// (<see cref="LiveConnections.Close"/>). One query a round for all the connections, none while there are none.
/// </summary>
/// <param name="connections">The open connections.</param>
/// <param name="signIns">The sign-ins.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LiveSignInCheckService(
    LiveConnections connections,
    RefreshTokenStore signIns,
    TimeProvider timeProvider,
    ILogger<LiveSignInCheckService> logger) : BackgroundService
{
    /// <summary>
    /// The pause between two rounds: the longest a connection outlives a sign-in ended elsewhere.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Closes the connections whose sign-in ended.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var open = connections.GetSignIns();
        if (open.Count == 0)
        {
            return;
        }

        var standing = await signIns.FindStandingIdsAsync(open, cancellationToken);
        foreach (var ended in open.Where(id => !standing.Contains(id)))
        {
            connections.Close(ended);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The database does not answer: the connections stay until the next round (or their token's expiry).
                LogFailed(logger, exception);
            }
        }
    }

    /// <summary>
    /// Logs a round that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sign-ins of the live connections could not be checked")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
