namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The digests of everything an archive time-stamp of one signer may cover, as the file holds it now (ETSI EN 319 122-1
/// §5.5.2, §5.5.3).
/// </summary>
/// <param name="Algorithm">The identifier of the digest's algorithm.</param>
/// <param name="Data">The digest of the signed data.</param>
/// <param name="Certificates">The digests of the certificates, in the order of the file.</param>
/// <param name="RevocationData">The digests of the revocation entries, in the order of the file.</param>
/// <param name="Attributes">The digest of every value of the unsigned attributes, with its attribute.</param>
internal sealed record CadesArchiveHashes(
    string Algorithm,
    byte[] Data,
    IReadOnlyList<byte[]> Certificates,
    IReadOnlyList<byte[]> RevocationData,
    IReadOnlyList<(CmsAttribute Attribute, byte[] Digest)> Attributes)
{
    /// <summary>
    /// Computes the digests.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="signer">The signer.</param>
    /// <param name="data">The signed data.</param>
    /// <param name="digest">The digest.</param>
    /// <param name="shared">The digests of another signer of the same file, data and algorithm: what the signers share is not
    /// computed again.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digests, or <see langword="null"/> when they cannot be computed now.</returns>
    public static async Task<CadesArchiveHashes?> OfAsync(CmsLayout file, CmsSignerLayout signer, ReadOnlyMemory<byte> data, ArchiveDigest digest, CadesArchiveHashes? shared, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(digest);
        var content = shared?.Data ?? await digest.HashAsync(data, cancellationToken);
        var certificates = shared?.Certificates ?? await EachAsync(file.Certificates, digest, cancellationToken);
        var revocationData = shared?.RevocationData ?? await EachAsync(file.RevocationData, digest, cancellationToken);
        if (content is null || certificates is null || revocationData is null)
        {
            return null;
        }

        var attributes = new List<(CmsAttribute Attribute, byte[] Digest)>();
        foreach (var attribute in signer.Attributes)
        {
            foreach (var value in attribute.Values)
            {
                if (await digest.HashAsync(Covered(attribute, value), cancellationToken) is not { } hash)
                {
                    return null;
                }

                attributes.Add((attribute, hash));
            }
        }

        return new CadesArchiveHashes(digest.Oid, content, certificates, revocationData, attributes);
    }

    /// <summary>
    /// The index of everything there is now.
    /// </summary>
    /// <returns>The index.</returns>
    public AtsHashIndex ToIndex() => new(Algorithm, Certificates, RevocationData, [.. Attributes.Select(static a => a.Digest)]);

    /// <summary>
    /// Whether everything an index names is there: an entry whose original is missing makes the index invalid.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>Whether it is.</returns>
    public bool Holds(AtsHashIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return index.Algorithm == Algorithm
            && AreAmong(index.Certificates, Certificates)
            && AreAmong(index.RevocationData, RevocationData)
            && AreAmong(index.Attributes, Attributes.Select(static a => a.Digest));
    }

    /// <summary>
    /// Whether an index names every value of the attributes asked for. What it leaves out is allowed, and not protected.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="isAsked">Which attributes are asked for.</param>
    /// <returns>Whether it does.</returns>
    public bool AreIndexed(AtsHashIndex index, Func<CmsAttribute, bool> isAsked)
    {
        ArgumentNullException.ThrowIfNull(index);
        return AreAmong(Attributes.Where(a => isAsked(a.Attribute)).Select(static a => a.Digest), index.Attributes);
    }

    /// <summary>
    /// Whether an index names every certificate and every revocation entry of the file.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>Whether it does.</returns>
    public bool IsValidationDataIndexed(AtsHashIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        return AreAmong(Certificates, index.Certificates) && AreAmong(RevocationData, index.RevocationData);
    }

    /// <summary>
    /// Whether every digest is one of others.
    /// </summary>
    /// <param name="digests">The digests.</param>
    /// <param name="others">The others.</param>
    /// <returns>Whether none is missing.</returns>
    private static bool AreAmong(IEnumerable<byte[]> digests, IEnumerable<byte[]> others)
    {
        var present = others.Select(static o => Convert.ToHexString(o)).ToHashSet(StringComparer.Ordinal);
        return digests.All(d => present.Contains(Convert.ToHexString(d)));
    }

    /// <summary>
    /// What stands for one value of an attribute: the attribute's type and the value, as the file encodes them.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="value">The value.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Covered(CmsAttribute attribute, BerValue value) => [.. attribute.Type.Encoded.Span, .. value.Encoded.Span];

    /// <summary>
    /// The digest of every value, whole as the file encodes it.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="digest">The digest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The digests, or <see langword="null"/> when they cannot be computed now.</returns>
    private static async Task<IReadOnlyList<byte[]>?> EachAsync(IReadOnlyList<BerValue> values, ArchiveDigest digest, CancellationToken cancellationToken)
    {
        var digests = new List<byte[]>();
        foreach (var value in values)
        {
            if (await digest.HashAsync(value.Encoded, cancellationToken) is not { } hash)
            {
                return null;
            }

            digests.Add(hash);
        }

        return digests;
    }
}
