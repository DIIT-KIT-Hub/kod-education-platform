using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// An integration event written in the same save as the change that raised it (the transactional outbox). The request
/// delivers it right after it succeeded; a message still due after <see cref="Grace"/> (the process stopped, a handler
/// failed) is delivered by <see cref="OutboxDispatcher"/>, again after a growing pause, until <see cref="MaxAttempts"/>
/// failures make it dead. Kept in the master database and in every organization's database.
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
    public OutboxMessage(string type, string payload, DateTimeOffset occurredAt)
    {
        Type = type;
        Payload = payload;
        OccurredAt = occurredAt;
        NextAttemptAt = occurredAt + Grace;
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
