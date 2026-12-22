namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// What a checkpoint of a trail's chain marks.
/// </summary>
public enum AuditCheckpointKind
{
    /// <summary>
    /// The chain of the trail begins (number 0): every entry written before it was taken into the chain, and from now on
    /// an entry outside the chain is a break.
    /// </summary>
    Genesis,

    /// <summary>
    /// The head of the chain as a verification found it whole (every <c>Audit:CheckpointMinutes</c>).
    /// </summary>
    Periodic,

    /// <summary>
    /// The last link the operator's archive took away: the verification starts after it.
    /// </summary>
    Archive,

    /// <summary>
    /// The operator accepted the trail as it is after a break (<c>audit-verify accept</c>): the verification starts here.
    /// </summary>
    Accepted,
}
