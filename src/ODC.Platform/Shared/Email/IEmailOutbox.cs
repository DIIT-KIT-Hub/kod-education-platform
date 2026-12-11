namespace ODC.Platform.Shared.Email;

/// <summary>
/// The outbox of e-mails (scoped): a message is stored in the master database before the request that causes it is
/// acknowledged, and the server sends it from there in the background with retries — the request never waits for the
/// mail server, and neither a restart nor a mail server that is down loses a message.
/// </summary>
public interface IEmailOutbox
{
    /// <summary>
    /// Gets a value indicating whether e-mail is configured; otherwise messages are dropped.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Adds an e-mail to the master database's unit of work of this scope: it is written by that database's next save,
    /// in the same transaction as the change it tells about, and nothing is written when that save does not happen. Use
    /// it before the save of the change (the code of an activation).
    /// </summary>
    /// <param name="message">The e-mail.</param>
    void Enqueue(EmailMessage message);

    /// <summary>
    /// Takes back the e-mails <see cref="Enqueue"/> added that no save has written yet: the change they tell about was
    /// refused (a validator, a conflict), so the next save of the scope must not send them.
    /// </summary>
    void Discard();

    /// <summary>
    /// Writes e-mails into the outbox now, in a save of their own, and returns once they are stored: for a message about
    /// a change already saved (an invitation, a new request). A failure throws, so the caller fails instead of
    /// acknowledging a message it lost.
    /// </summary>
    /// <param name="messages">The e-mails.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken);
}
