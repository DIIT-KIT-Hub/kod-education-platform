using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What the visitors who sign a file of their own share of the relay (<see cref="EuSignRelay"/>): a lane beside that of the
/// signed-in people, the number of their messages in a minute, and a log nobody can fill without a sign-in.
/// </summary>
internal sealed class VisitorRelay : IDisposable
{
    /// <summary>
    /// The largest body of a visitor's request, Base64 text: the messages to the providers are a few kilobytes.
    /// </summary>
    public const int MaxBodyLength = 256 * 1024;

    /// <summary>
    /// The largest answer of a provider passed on to a visitor, in bytes: a certificate lookup brings a few of them.
    /// </summary>
    public const int MaxAnswer = 2 * 1024 * 1024;

    /// <summary>
    /// How many places of the lane one client address may hold.
    /// </summary>
    private const int Share = 4;

    /// <summary>
    /// The setting of the lane's size.
    /// </summary>
    private const string SizeSetting = "Signing:PublicTool:ConcurrentRequests";

    /// <summary>
    /// Counts the messages of all visitors. One window for the whole process: the first request makes it, since a server's
    /// share of the limit is read from the services of a request.
    /// </summary>
    private readonly PartitionedRateLimiter<HttpContext> _total;

    /// <summary>
    /// Initializes a new instance of the <see cref="VisitorRelay"/> class.
    /// </summary>
    /// <param name="options">The signing settings.</param>
    /// <param name="time">The clock.</param>
    /// <param name="throttle">Keeps the log from filling.</param>
    /// <param name="loggerFactory">Makes the logger of the relay's category.</param>
    public VisitorRelay(IOptions<SigningOptions> options, TimeProvider time, LogThrottle throttle, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        var settings = options.Value.PublicTool;
        Lane = new RelayLane(settings.ConcurrentRequests, Math.Min(Share, settings.ConcurrentRequests), RelayLane.Wait, time)
        {
            MaxRequest = MaxBodyLength,
            MaxAnswer = MaxAnswer,
            HolderInLog = "a visitor of /sign-file",
            SizeSetting = SizeSetting,
            ShareSetting = $"{Share} at most, or {SizeSetting} when that is less",
        };
        Logger = new ThrottledLogger(loggerFactory.CreateLogger(EuSignRelay.LogCategory), throttle);
        _total = PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetFixedWindowLimiter(
            string.Empty,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(context, settings.RequestsInTotal), Window = TimeSpan.FromMinutes(1) }));
    }

    /// <summary>
    /// Gets the lane.
    /// </summary>
    public RelayLane Lane { get; }

    /// <summary>
    /// Gets the logger: one line of a kind in half a minute.
    /// </summary>
    public ILogger Logger { get; }

    /// <summary>
    /// Counts a message among those of all visitors.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Whether it may be sent.</returns>
    public bool TryCount(HttpContext context)
    {
        using var lease = _total.AttemptAcquire(context);
        return lease.IsAcquired;
    }

    /// <inheritdoc />
    public void Dispose() => _total.Dispose();

    /// <summary>
    /// Lets one line of each kind through in half a minute: a visitor may name a wrong host as often as the limits allow.
    /// </summary>
    /// <param name="inner">The logger.</param>
    /// <param name="throttle">Counts the lines.</param>
    private sealed class ThrottledLogger(ILogger inner, LogThrottle throttle) : ILogger
    {
        /// <summary>
        /// The interval: shorter than that of the lane, whose own lines already carry the number of refusals.
        /// </summary>
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => inner.BeginScope(state);

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // The name of the event is that of the method that logs it: a constant of the code.
            if (throttle.Count($"visitor-relay:{eventId.Name}", Interval) is not null)
            {
                inner.Log(logLevel, eventId, state, exception, formatter);
            }
        }
    }
}
