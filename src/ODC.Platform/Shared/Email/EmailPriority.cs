namespace ODC.Platform.Shared.Email;

/// <summary>
/// Which e-mails go first when many wait (audit RATE-10): a code lives for minutes, and a flood of notices must not hold
/// it. The numbers are the order of the queue (<c>email_outbox.priority</c>).
/// </summary>
public enum EmailPriority
{
    /// <summary>
    /// A code somebody waits for, or a notice about the security of their account.
    /// </summary>
    Security = 0,

    /// <summary>
    /// An invitation to a new account.
    /// </summary>
    Invitation = 1,

    /// <summary>
    /// Anything else: a new request to the support.
    /// </summary>
    Notice = 2,
}
