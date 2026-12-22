using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// An integration event written in the same save as the change that raised it (the transactional outbox). The request
/// delivers it right after it succeeded; a message still due after <see cref="Grace"/> (the process stopped, a handler
/// failed) is delivered by <see cref="OutboxDispatcher"/>, again after a growing pause, until <see cref="MaxAttempts"/>
/// failures make it dead. Kept in the master database and in every organization's database. The messages one scope (a
/// request, a reaction) writes share a <see cref="Batch"/>; one of them that <see cref="GoesFirst"/> (an admission of
/// guests) is delivered before the others of its batch, which wait while it is due (review R4-Q01).
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>
    /// The failed deliveries after which a message is dead.
    /// </summary>
    public const int MaxAttempts = 10;

    /// <summary>
    /// The longest error kept.
    /// </summary>
    public const int MaxErrorLength = 2000;

    /// <summary>
    /// The longest event name.
    /// </summary>
    public const int MaxTypeLength = 200;

    /// <summary>
    /// The length of a W3C <c>traceparent</c> (version 00).
    /// </summary>
    public const int TraceParentLength = 55;

    /// <summary>
    /// How long the dispatcher leaves a new message to the request that wrote it.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The pauses after the first failures (then an hour).
    /// </summary>
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)];

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxMessage"/> class.
    /// </summary>
    /// <param name="type">The event's stable name.</param>
    /// <param name="payload">The event as JSON.</param>
    /// <param name="occurredAt">When it was written.</param>
    /// <param name="batch">The messages written with it (<see langword="null"/>: a batch of its own).</param>
    /// <param name="goesFirst">Whether the others of its batch wait for it.</param>
    /// <param name="traceParent">The W3C <c>traceparent</c> of the work that wrote it, or null.</param>
    public OutboxMessage(string type, string payload, DateTimeOffset occurredAt, Guid? batch = null, bool goesFirst = false, string? traceParent = null)
    {
        TraceParent = traceParent is { Length: TraceParentLength } ? traceParent : null;
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
        NextAttemptAt = occurredAt + Grace;
        Batch = batch ?? Id;
        GoesFirst = goesFirst;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxMessage"/> class (EF Core).
    /// </summary>
    private OutboxMessage()
    {
        Type = string.Empty;
        Payload = "{}";
    }

    /// <summary>
    /// Gets the identifier (also the key of the inbox rows of its handlers).
    /// </summary>
    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>
    /// Gets the event's stable name (<see cref="IntegrationEventAttribute"/>).
    /// </summary>
    public string Type { get; private set; }

    /// <summary>
    /// Gets the event as JSON.
    /// </summary>
    public string Payload { get; private set; }

    /// <summary>
    /// Gets when it was written.
    /// </summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>
    /// Gets the messages written with it: the scope that wrote them (a request, a reaction), or the message itself.
    /// </summary>
    public Guid Batch { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the other messages of its batch are delivered only after it (an event marked
    /// <see cref="IntegrationEventAttribute.First"/>): while it is neither processed nor dead they wait.
    /// </summary>
    public bool GoesFirst { get; private set; }

    /// <summary>
    /// Gets the W3C <c>traceparent</c> of the request or reaction that wrote it: its delivery, however late, continues
    /// that trace, so the spans, log lines and audit entries of the reactions share the trace identifier of the request
    /// that caused them (OpenTelemetry messaging conventions). Null when it was written outside a trace.
    /// </summary>
    public string? TraceParent { get; private set; }

    /// <summary>
    /// Gets the failed deliveries so far.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// Gets when the dispatcher may deliver it next.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>
    /// Gets when every handler had it, if they did.
    /// </summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>
    /// Gets when it was given up, if it was.
    /// </summary>
    public DateTimeOffset? DeadAt { get; private set; }

    /// <summary>
    /// Gets the last error.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Records that every handler had it.
    /// </summary>
    /// <param name="now">The current moment.</param>
    public void Processed(DateTimeOffset now)
    {
        ProcessedAt = now;
        Error = null;
    }

    /// <summary>
    /// Puts the delivery off without counting an attempt: a message of a batch whose first message is still due waits
    /// for it, and is delivered right after it (also sooner than the grace a request's new message has).
    /// </summary>
    /// <param name="until">When it may be delivered (when the message it waits for is tried again).</param>
    public void Postpone(DateTimeOffset until) => NextAttemptAt = until;

    /// <summary>
    /// Brings a dead message back (the operator's <c>outbox retry</c>, review R4-Q06): no failed attempt counted, due at
    /// once. Its last error stays until a delivery succeeds or fails again.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="false"/> when the message is not dead (nothing changes).</returns>
    public bool Revive(DateTimeOffset now)
    {
        if (DeadAt is null)
        {
            return false;
        }

        DeadAt = null;
        Attempts = 0;
        NextAttemptAt = now;
        return true;
    }

    /// <summary>
    /// Records a failed delivery and plans the next one.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <param name="error">What failed.</param>
    /// <returns><see langword="true"/> when the message is dead now.</returns>
    public bool Failed(DateTimeOffset now, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        if (Attempts >= MaxAttempts)
        {
            DeadAt = now;
            return true;
        }

        NextAttemptAt = now + (Attempts <= Pauses.Length ? Pauses[Attempts - 1] : TimeSpan.FromHours(1));
        return false;
    }
}
