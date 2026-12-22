using System.Linq.Expressions;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// An e-mail waiting to be sent (master table <c>email_outbox</c>): the message encrypted with Data Protection (it may
/// hold an activation code), the attempts and the next one. A sent message is deleted at once. One that failed every
/// attempt, one the mail server refused for good and one that cannot be read or written is dead (<see cref="FailedAt"/>):
/// kept <see cref="KeptDead"/> for the operator, who lists it, brings it back (<see cref="Revive"/>) or discards it
/// (operator command <c>email</c>, review R4-W02), then it goes.
/// </summary>
public sealed class OutboxEmail : Entity
{
    /// <summary>
    /// How many times a message is tried.
    /// </summary>
    public const int MaxAttempts = 10;

    /// <summary>
    /// The longest error kept.
    /// </summary>
    public const int MaxErrorLength = 200;

    /// <summary>
    /// How long a dead message is kept for the operator (like a dead outbox message).
    /// </summary>
    public static readonly TimeSpan KeptDead = TimeSpan.FromDays(30);

    /// <summary>
    /// The next attempt of a message the operator made due (review R4-A02): a moment past on every clock. The operator's
    /// command writes it on one machine and the senders compare it with the clocks of theirs, so the present moment of a
    /// clock running ahead kept the message waiting elsewhere.
    /// </summary>
    internal static readonly DateTimeOffset DueAtOnce = DateTimeOffset.UnixEpoch;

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
    /// <param name="priority">Which e-mails go first when many wait.</param>
    public OutboxEmail(byte[] payload, DateTimeOffset createdAt, Guid? id = null, EmailPriority priority = EmailPriority.Notice)
    {
        Priority = (int)priority;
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
    /// Gets its place among the waiting messages (<see cref="EmailPriority"/>, kept as its number: the queue is ordered by
    /// it).
    /// </summary>
    public int Priority { get; private set; }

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
    /// Gets when it died (every attempt failed, or it was refused for good, or it cannot be read or written), or null.
    /// </summary>
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>
    /// Gets the kind of the last failure that made it wait (no addresses or texts): its own, or the session's it was put
    /// off with (review R4-X05: so the operator tells a message put off from a new one). A sender that claims the message
    /// forgets it.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Gets the pause after the first failed attempt.
    /// </summary>
    internal static TimeSpan FirstPause => Pauses[0];

    /// <summary>
    /// Gives a claimed message back untried (the sender stopped, or its lease is about to run out): due again at once,
    /// no attempt counted.
    /// </summary>
    /// <param name="now">The time.</param>
    public void Release(DateTimeOffset now) => NextAttemptAt = now;

    /// <summary>
    /// Puts an untried message off to a moment without counting an attempt (review R4-W01): the session failed for a
    /// reason of the cabinet's side or of the connection, not of this message, so it waits with the message that met it —
    /// until the operator resumes the waiting e-mails at the latest (<see cref="Waits"/>, review R4-X05).
    /// </summary>
    /// <param name="until">When it is tried next.</param>
    /// <param name="error">The kind of the session's failure (no addresses or texts).</param>
    public void Postpone(DateTimeOffset until, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        NextAttemptAt = until;
        LastError = Shorten(error);
    }

    /// <summary>
    /// Records a refusal for good (an unknown mailbox, a policy against this message, an address that cannot be written,
    /// a payload that cannot be read): an attempt counted and the message dead at once, kept for the operator instead of
    /// deleted (review R4-W02), so <c>email retry</c> can bring it back once the cause is fixed.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <param name="error">The kind of the refusal (no addresses or texts).</param>
    public void Refused(DateTimeOffset now, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        LastError = Shorten(error);
        FailedAt = now;
    }

    /// <summary>
    /// Brings a dead message back (the operator's <c>email retry</c>, review R4-W02): no failed attempt counted, due at
    /// once on every server (<see cref="DueAtOnce"/>). Its last error stays until it is sent or fails again.
    /// </summary>
    /// <returns><see langword="false"/> when the message is not dead (nothing changes).</returns>
    public bool Revive()
    {
        if (FailedAt is null)
        {
            return false;
        }

        FailedAt = null;
        Attempts = 0;
        NextAttemptAt = DueAtOnce;
        return true;
    }

    /// <summary>
    /// Records a failed attempt: the next one after a growing pause, or none after <see cref="MaxAttempts"/>.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <param name="error">The kind of the failure.</param>
    public void Failed(DateTimeOffset now, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Attempts++;
        LastError = Shorten(error);
        if (Attempts >= MaxAttempts)
        {
            FailedAt = now;
            return;
        }

        NextAttemptAt = now + Pauses[Math.Min(Attempts, Pauses.Length) - 1];
    }

    /// <summary>
    /// The messages put off to a later attempt after a failure, their own or of the session (reviews R4-X05, R4-W02): what
    /// the operator's <c>email resume</c> makes due again. A message a sender claimed is none of them, so no second server
    /// sends it meanwhile: a claim forgets the last error. The condition asks no clock (review R4-A02): a message whose
    /// next attempt has come and that no sender took yet waits still, and one the operator made due does not.
    /// </summary>
    /// <returns>The condition.</returns>
    internal static Expression<Func<OutboxEmail, bool>> Waits() => static e => e.FailedAt == null && e.LastError != null && e.NextAttemptAt > DueAtOnce;

    /// <summary>
    /// Cuts an error to the column.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>At most <see cref="MaxErrorLength"/> characters of it.</returns>
    private static string Shorten(string error) => error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
}
