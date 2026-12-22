namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// A link the operator's acceptance took out of a trail's chain (table <c>audit_links_quarantine</c>): one written past
/// the application with a number no chain reaches, or one that follows it (<see cref="AuditChain"/>,
/// <c>audit-verify accept</c>). Kept as it was, as evidence; never changed nor deleted
/// (<c>audit_links_quarantine_append_only</c>).
/// </summary>
public sealed class QuarantinedAuditLink
{
    /// <summary>
    /// Initializes a new instance of the <see cref="QuarantinedAuditLink"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="sequence">The number the link had.</param>
    /// <param name="entryId">The entry it named.</param>
    /// <param name="hash">Its hash.</param>
    /// <param name="quarantinedAt">When it was taken out of the chain.</param>
    public QuarantinedAuditLink(Guid id, long sequence, Guid entryId, byte[] hash, DateTimeOffset quarantinedAt)
    {
        Id = id;
        Sequence = sequence;
        EntryId = entryId;
        Hash = hash;
        QuarantinedAt = quarantinedAt;
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets the number the link had.
    /// </summary>
    public long Sequence { get; private set; }

    /// <summary>
    /// Gets the entry it named (there may be none).
    /// </summary>
    public Guid EntryId { get; private set; }

    /// <summary>
    /// Gets its hash.
    /// </summary>
    public byte[] Hash { get; private set; }

    /// <summary>
    /// Gets when it was taken out of the chain.
    /// </summary>
    public DateTimeOffset QuarantinedAt { get; private set; }
}
