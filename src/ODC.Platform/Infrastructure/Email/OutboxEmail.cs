using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// An e-mail waiting to be sent (master table <c>email_outbox</c>): the message encrypted with Data Protection (it may
/// hold an activation code), the attempts and the next one. A sent or refused message is deleted at once; one that
/// failed every attempt stays a week for the operator, then goes.
/// </summary>
public sealed class OutboxEmail : Entity
{
    /// <summary>
    /// How many times a message is tried.
    /// </summary>
    public const int MaxAttempts = 10;

    /// <summary>
    /// The pauses after the failed attempts (the last one repeats).
    /// </summary>
    private static readonly TimeSpan[] Pauses =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), TimeSpan.FromHours(8),
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxEmail"/> class.
    /// </summary>
    /// <param name="payload">The encrypted message.</param>
    /// <param name="createdAt">When it was queued.</param>
    /// <param name="id">The identifier (also the e-mail's <c>Message-ID</c>): one derived from the outbox message whose
    /// reaction sends it, so a second delivery of that reaction queues nothing new and, should the first be sent already,
    /// sends the same e-mail (review R4-Q04); <see langword="null"/> for a new one.</param>
    public OutboxEmail(byte[] payload, DateTimeOffset createdAt, Guid? id = null)
    {
        Payload = payload ?? throw new ArgumentNullException(nameof(payload));
        CreatedAt = createdAt;
        NextAttemptAt = createdAt;
        if (id is { } key)
        {
            Id = key;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxEmail"/> class for EF Core materialization.
    /// </summary>
    private OutboxEmail()
    {
        Payload = [];
    }

    /// <summary>
    /// Gets the encrypted message.
    /// </summary>
    public byte[] Payload { get; private set; }

    /// <summary>
    /// Gets when it was queued.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the failed attempts.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// Gets when it is tried next.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>
    /// Gets when it failed for good (every attempt), or null.
    /// </summary>
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>
    /// Gets the kind of the last failure (no addresses or texts).
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Gives a claimed message back untried (the sender stopped, or its lease is about to run out): due again at once,
    /// no attempt counted.
    /// </summary>
    /// <param name="now">The time.</param>
    public void Release(DateTimeOffset now) => NextAttemptAt = now;

    /// <summary>
    /// Records a failed attempt: the next one after a growing pause, or none after <see cref="MaxAttempts"/>.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <param name="error">The kind of the failure.</param>
    public void Failed(DateTimeOffset now, string error)
    {
        Attempts++;
        LastError = error.Length > 200 ? error[..200] : error;
        if (Attempts >= MaxAttempts)
        {
            FailedAt = now;
            return;
        }

        NextAttemptAt = now + Pauses[Math.Min(Attempts, Pauses.Length) - 1];
    }
}
