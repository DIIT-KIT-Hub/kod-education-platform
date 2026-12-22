namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// A sealed point of a trail's chain (table <c>audit_checkpoints</c>): the number and hash of a link, sealed with a key
/// the database never holds (<see cref="AuditChain.Seal"/>), and copied outside the database (<see cref="AuditAnchors"/>),
/// which is what makes a rewritten, shortened or emptied trail show. Never changed nor deleted
/// (<c>audit_checkpoints_append_only</c>).
/// </summary>
public sealed class AuditCheckpoint
{
    /// <summary>
    /// The length of <see cref="KeyId"/>.
    /// </summary>
    public const int KeyIdLength = 16;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditCheckpoint"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="kind">What it marks.</param>
    /// <param name="sequence">The number of the link it seals (0: before the first).</param>
    /// <param name="hash">The hash of that link (32 zero bytes before the first).</param>
    /// <param name="createdAt">When it was written.</param>
    /// <param name="keyId">The fingerprint of the chain's key that sealed it.</param>
    /// <param name="seal">The seal.</param>
    public AuditCheckpoint(Guid id, AuditCheckpointKind kind, long sequence, byte[] hash, DateTimeOffset createdAt, string keyId, byte[] seal)
    {
        Id = id;
        Kind = kind;
        Sequence = sequence;
        Hash = hash;
        CreatedAt = createdAt;
        KeyId = keyId;
        Seal = seal;
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets what it marks.
    /// </summary>
    public AuditCheckpointKind Kind { get; private set; }

    /// <summary>
    /// Gets the number of the link it seals.
    /// </summary>
    public long Sequence { get; private set; }

    /// <summary>
    /// Gets the hash of the link it seals.
    /// </summary>
    public byte[] Hash { get; private set; }

    /// <summary>
    /// Gets when it was written.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the fingerprint of the chain's key that sealed it (<see cref="AuditChainKey.Id"/>).
    /// </summary>
    public string KeyId { get; private set; }

    /// <summary>
    /// Gets the seal: HMAC-SHA256 with the trail's checkpoint key over everything above.
    /// </summary>
    public byte[] Seal { get; private set; }
}
