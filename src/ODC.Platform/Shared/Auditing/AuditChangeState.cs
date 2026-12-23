namespace ODC.Platform.Shared.Auditing;

/// <summary>
/// What happened to an entity in the record of an audit entry. The records keep the names, so a member is never renamed.
/// </summary>
public enum AuditChangeState
{
    /// <summary>
    /// The entity was added.
    /// </summary>
    Added,

    /// <summary>
    /// Properties of the entity changed.
    /// </summary>
    Modified,

    /// <summary>
    /// The entity was removed.
    /// </summary>
    Deleted,

    /// <summary>
    /// No entity: the record was too long and was cut here.
    /// </summary>
    Truncated,
}
