namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// What a refusal of the mail server means for the queue (<see cref="SmtpRefusals"/>).
/// </summary>
internal enum SmtpRefusal
{
    /// <summary>
    /// For now (a 4xx answer, a full mailbox, a mail system or network on the way): this message is tried again after a
    /// pause; the others of the batch go on.
    /// </summary>
    Transient,

    /// <summary>
    /// For good, for this message or its recipient (an unknown mailbox, a policy refusing it, its content): this message
    /// alone is dropped.
    /// </summary>
    Permanent,

    /// <summary>
    /// Caused by the cabinet's own side (its sign-in, its sender address, the protocol): every message would be refused
    /// alike, so none is dropped — this one and the rest of the batch are tried again after a pause, and the operator is
    /// told in the log.
    /// </summary>
    Ours,
}
