namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// What a refusal of the mail server means for the queue (<see cref="SmtpRefusals"/>).
/// </summary>
internal enum SmtpRefusal
{
    /// <summary>
    /// For now (a 4xx answer to a transaction whose sender the server accepted, a full mailbox, a mail system or network
    /// on the way, or a code of the cabinet's own side to such a transaction): this message is tried again after a pause;
    /// the others of the batch go on.
    /// </summary>
    Transient,

    /// <summary>
    /// For good, for this message or its recipient (an unknown mailbox, an address refused, a policy refusing it, its
    /// content): this message alone is dropped — once its session showed the refusal was not the same for other
    /// recipients (review R4-V03) and did not end with it before anything was delivered (review R4-A02).
    /// </summary>
    Permanent,

    /// <summary>
    /// Caused by the cabinet's own side or the session before the server accepted its sender (<c>MAIL FROM</c> refused —
    /// for good or, review R4-Y03, for now: a 4xx there —, a sign-in demanded there): every message would be refused
    /// alike, so none is dropped — this one counts an attempt, and the
    /// rest of the batch waits for it with no session opened before then, unless the session already delivered a message
    /// (review R4-X01: then the server works for the cabinet, and the rest is due again at once); the operator is told
    /// in the log.
    /// </summary>
    Ours,
}
