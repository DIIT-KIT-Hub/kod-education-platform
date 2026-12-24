using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The key of the audit chains (<see cref="AuditChainKeys"/>): 256 random bits the databases never hold in the clear (the
/// master keeps them encrypted with Data Protection), from which every trail derives two keys of its own by HKDF — one
/// for its links, one for its checkpoints —, so a link of one trail is no link of another and a checkpoint is never
/// mistaken for a link.
/// </summary>
public sealed class AuditChainKey
{
    /// <summary>
    /// The secret.
    /// </summary>
    private readonly byte[] _secret;

    /// <summary>
    /// The derived keys of each trail.
    /// </summary>
    private readonly ConcurrentDictionary<string, (byte[] Links, byte[] Checkpoints)> _trails = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditChainKey"/> class.
    /// </summary>
    /// <param name="secret">The secret (32 bytes).</param>
    public AuditChainKey(byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length != 32)
        {
            throw new ArgumentException("The key of the audit chains has 32 bytes.", nameof(secret));
        }

        _secret = secret;
        Id = Convert.ToHexStringLower(HMACSHA256.HashData(secret, "ODC audit chain key id"u8))[..AuditCheckpoint.KeyIdLength];
    }

    /// <summary>
    /// Gets the fingerprint of the key (16 hexadecimal digits): it names the key in the checkpoints and in the files of
    /// the anchors without revealing it.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the key of the seals in the record of the erased accounts (<see cref="ErasureLedger"/>).
    /// </summary>
    internal byte[] Erasures => Derive(_secret, "erasures", string.Empty);

    /// <summary>
    /// The key of a trail's links.
    /// </summary>
    /// <param name="trail">The trail (<see cref="AuditChain.TrailOf"/>).</param>
    /// <returns>The key.</returns>
    internal byte[] LinksOf(string trail) => Of(trail).Links;

    /// <summary>
    /// The key of a trail's checkpoints.
    /// </summary>
    /// <param name="trail">The trail (<see cref="AuditChain.TrailOf"/>).</param>
    /// <returns>The key.</returns>
    internal byte[] CheckpointsOf(string trail) => Of(trail).Checkpoints;

    /// <summary>
    /// Derives a key of a trail (HKDF-SHA256).
    /// </summary>
    /// <param name="secret">The secret.</param>
    /// <param name="use">What the key is for.</param>
    /// <param name="trail">The trail.</param>
    /// <returns>The key (32 bytes).</returns>
    private static byte[] Derive(byte[] secret, string use, string trail)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, [], Encoding.UTF8.GetBytes($"ODC audit chain {use} v1\n{trail}"));

    /// <summary>
    /// The derived keys of a trail.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <returns>The keys.</returns>
    private (byte[] Links, byte[] Checkpoints) Of(string trail)
        => _trails.GetOrAdd(trail, static (name, secret) => (Derive(secret, "links", name), Derive(secret, "checkpoints", name)), _secret);
}
