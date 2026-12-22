namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The place of an audit entry in its trail's chain (table <c>audit_links</c>, beside <c>audit_entries</c> of the same
/// database): the next number of the trail and the keyed hash of the entry's content bound to the hash of the link before
/// it (<see cref="AuditChain"/>). Written only by the commit that writes the entry, under the trail's lock, so the chain
/// never forks; never changed, and deleted only with the archived entries (<c>audit_links_append_only</c>).
/// </summary>
public sealed class AuditLink
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLink"/> class.
    /// </summary>
    /// <param name="sequence">The number in the trail.</param>
    /// <param name="entryId">The entry.</param>
    /// <param name="hash">The keyed hash (32 bytes).</param>
    public AuditLink(long sequence, Guid entryId, byte[] hash)
    {
        Sequence = sequence;
        EntryId = entryId;
        Hash = hash;
    }

    /// <summary>
    /// Gets the number in the trail (1, 2, …; archiving takes a prefix away, never a number back).
    /// </summary>
    public long Sequence { get; private set; }

    /// <summary>
    /// Gets the entry (<c>audit_entries.id</c>; no foreign key: the archive deletes the entries before the links).
    /// </summary>
    public Guid EntryId { get; private set; }

    /// <summary>
    /// Gets the keyed hash: HMAC-SHA256 of the number, the previous link's hash and the entry's canonical content.
    /// </summary>
    public byte[] Hash { get; private set; }
}
