using System.Threading.Channels;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Web.Realtime;

/// <summary>
/// Closes the live connections of this server whose sign-in no longer stands (review PIPE-04): one ended on another server,
/// or over by its idle timeout or absolute lifetime. What ends on this server closes at once
/// (<see cref="LiveConnections.Close"/>), and with a broker the end on another server calls for a round at once. One query
/// a round for all the connections, none while there are none.
/// </summary>
/// <param name="connections">The open connections.</param>
/// <param name="signIns">The sign-ins.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="signals">The signals between the processes (none in a process alone).</param>
internal sealed partial class LiveSignInCheckService(
    LiveConnections connections,
    RefreshTokenStore signIns,
    TimeProvider timeProvider,
    ILogger<LiveSignInCheckService> logger,
    ISignals? signals = null) : BackgroundService
{
    /// <summary>
    /// The pause between two rounds: the longest a connection outlives a sign-in ended elsewhere.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The least time between two rounds, however many signals come (each round is a query).
    /// </summary>
    internal static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(1);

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
        // Signals that come while a round runs ask for one more.
        var ended = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        using var subscription = signals?.Subscribe(SignalNames.SignInEnded, _ => ended.Writer.TryWrite(true));
        using var timer = new PeriodicTimer(Period, timeProvider);

        // Each wait stands until it is over: a round the other one called for begins no second wait.
        var tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
        var signal = ended.Reader.WaitToReadAsync(stoppingToken).AsTask();
        while (true)
        {
            if (await Task.WhenAny(tick, signal) == tick)
            {
                if (!await tick)
                {
                    return;
                }

                tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
            }
            else
            {
                await signal;
                await Task.Delay(ShortestPause, timeProvider, stoppingToken);
                _ = ended.Reader.TryRead(out _);
                signal = ended.Reader.WaitToReadAsync(stoppingToken).AsTask();
            }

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
