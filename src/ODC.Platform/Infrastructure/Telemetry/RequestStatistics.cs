namespace ODC.Platform.Infrastructure.Telemetry;

/// <summary>
/// What one HTTP request did, gathered while it runs for its one log line (the "canonical log line" of Stripe, the
/// "wide event" of Honeycomb): the outermost command or query it handled, the error code it answered, and the database
/// commands it sent with their time. The host begins one per request (<see cref="Begin"/>, kept in an
/// <see cref="AsyncLocal{T}"/> that flows into everything the request awaits) and writes it into the request's line when
/// the request ends; the pipeline and the database interceptor add to it. Outside a request (background services, the
/// start) there is none and nothing is counted. Safe for the parallel work of one request (a read across organizations).
/// </summary>
public sealed class RequestStatistics
{
    /// <summary>
    /// The statistics of the request the current code runs for.
    /// </summary>
    private static readonly AsyncLocal<RequestStatistics?> Ambient = new();

    /// <summary>
    /// The database commands sent.
    /// </summary>
    private long _commands;

    /// <summary>
    /// Their time, in ticks.
    /// </summary>
    private long _ticks;

    /// <summary>
    /// The outermost command or query.
    /// </summary>
    private string? _request;

    /// <summary>
    /// The error code of the answer.
    /// </summary>
    private string? _errorCode;

    /// <summary>
    /// Gets the statistics of the request the current code runs for, or <see langword="null"/>.
    /// </summary>
    public static RequestStatistics? Current => Ambient.Value;

    /// <summary>
    /// Gets the number of database commands the request sent.
    /// </summary>
    public long DatabaseCommands => Interlocked.Read(ref _commands);

    /// <summary>
    /// Gets the time the database took for them.
    /// </summary>
    public TimeSpan DatabaseTime => TimeSpan.FromTicks(Interlocked.Read(ref _ticks));

    /// <summary>
    /// Gets the outermost command or query the request handled (<c>CreateDocument</c>), or null.
    /// </summary>
    public string? Request => Volatile.Read(ref _request);

    /// <summary>
    /// Gets the machine code of the error the request answered (<c>validation</c>, <c>internal_error</c>), or null.
    /// </summary>
    public string? ErrorCode => Volatile.Read(ref _errorCode);

    /// <summary>
    /// Begins the statistics of a request in the current flow of execution.
    /// </summary>
    /// <returns>The statistics.</returns>
    public static RequestStatistics Begin()
    {
        var statistics = new RequestStatistics();
        Ambient.Value = statistics;
        return statistics;
    }

    /// <summary>
    /// Counts a database command.
    /// </summary>
    /// <param name="duration">How long it took.</param>
    public void CountCommand(TimeSpan duration)
    {
        Interlocked.Increment(ref _commands);
        Interlocked.Add(ref _ticks, duration.Ticks);
    }

    /// <summary>
    /// Names the command or query the request handles; the first one, the outermost, stays.
    /// </summary>
    /// <param name="request">The request's name.</param>
    public void Handling(string request) => Interlocked.CompareExchange(ref _request, request, null);

    /// <summary>
    /// Records the error code the request answers (the last one stays: the outermost step decides the answer).
    /// </summary>
    /// <param name="code">The code.</param>
    public void Answered(string code) => Volatile.Write(ref _errorCode, code);
}
