using System.Formats.Asn1;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A CMS signed-data file taken apart into the very bytes of its parts (RFC 5652 §5.1), and put together again with more in it:
/// what stood there is copied as it stands, and only the lengths of the values around an addition are written anew. An
/// archive time-stamp is computed over the encodings of the file, and a library that decodes a file and writes it again
/// (<see cref="System.Security.Cryptography.Pkcs.SignedCms"/>) may change them.
/// </summary>
internal sealed record CmsLayout
{
    /// <summary>
    /// The version of signed data whose revocation entries are of another format than a list (RFC 5652 §5.1).
    /// </summary>
    public const int OtherRevocationVersion = 5;

    /// <summary>
    /// The most values of one set of the file.
    /// </summary>
    private const int MaxValues = 10_000;

    /// <summary>
    /// The longest file that is read: 256 MB.
    /// </summary>
    private const int MaxLength = 256 * 1024 * 1024;

    /// <summary>
    /// Gets a value indicating whether anything follows the signed data in the file.
    /// </summary>
    public required bool HasTrailingData { get; init; }

    /// <summary>
    /// Gets the outer value (<c>ContentInfo</c>).
    /// </summary>
    public required BerValue ContentInfo { get; init; }

    /// <summary>
    /// Gets the identifier of the outer value's content.
    /// </summary>
    public required BerValue ContentType { get; init; }

    /// <summary>
    /// Gets the explicit tag around the signed data.
    /// </summary>
    public required BerValue Wrapper { get; init; }

    /// <summary>
    /// Gets the signed data.
    /// </summary>
    public required BerValue SignedData { get; init; }

    /// <summary>
    /// Gets the version of the signed data.
    /// </summary>
    public required BerValue Version { get; init; }

    /// <summary>
    /// Gets the set of the digest algorithms.
    /// </summary>
    public required BerValue DigestAlgorithmSet { get; init; }

    /// <summary>
    /// Gets the digest algorithms.
    /// </summary>
    public required IReadOnlyList<BerValue> DigestAlgorithms { get; init; }

    /// <summary>
    /// Gets the encapsulated content with its type.
    /// </summary>
    public required BerValue Encapsulated { get; init; }

    /// <summary>
    /// Gets the type of the encapsulated content.
    /// </summary>
    public required BerValue EncapsulatedType { get; init; }

    /// <summary>
    /// Gets the signed bytes the file holds, or <see langword="null"/> of a detached signature.
    /// </summary>
    public byte[]? Content { get; init; }

    /// <summary>
    /// Gets the set of the certificates, if there is one.
    /// </summary>
    public BerValue? CertificateSet { get; init; }

    /// <summary>
    /// Gets the certificates.
    /// </summary>
    public IReadOnlyList<BerValue> Certificates { get; init; } = [];

    /// <summary>
    /// Gets the set of the revocation entries, if there is one.
    /// </summary>
    public BerValue? RevocationSet { get; init; }

    /// <summary>
    /// Gets the revocation entries.
    /// </summary>
    public IReadOnlyList<BerValue> RevocationData { get; init; } = [];

    /// <summary>
    /// Gets the set of the signers.
    /// </summary>
    public required BerValue SignerSet { get; init; }

    /// <summary>
    /// Gets the signers in the order of the file.
    /// </summary>
    public required IReadOnlyList<CmsSignerLayout> Signers { get; init; }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="file">The file (BER or DER).</param>
    /// <returns>Its parts, or <see langword="null"/> when it is no signed data with signed attributes or goes beyond a limit.</returns>
    public static CmsLayout? Read(ReadOnlyMemory<byte> file)
    {
        if (file.Length > MaxLength)
        {
            return null;
        }

        try
        {
            var contentInfo = BerValue.Read(file);
            if (contentInfo.Tag != Asn1Tag.Sequence
                || BerValue.ReadAll(contentInfo.Content, 2) is not [var contentType, var wrapper]
                || OidOf(contentType) != Oids.SignedData
                || wrapper.Tag != Context(0)
                || BerValue.ReadAll(wrapper.Content, 1) is not [var signedData]
                || signedData.Tag != Asn1Tag.Sequence)
            {
                return null;
            }

            var fields = BerValue.ReadAll(signedData.Content, 6);
            if (fields.Count < 4 || fields[0].Tag != Asn1Tag.Integer || fields[1].Tag != Asn1Tag.SetOf || fields[2].Tag != Asn1Tag.Sequence || fields[^1].Tag != Asn1Tag.SetOf)
            {
                return null;
            }

            var next = 3;
            var certificates = fields[next].Tag == Context(0) ? fields[next++] : null;
            var revocation = fields[next].Tag == Context(1) ? fields[next++] : null;
            if (next != fields.Count - 1)
            {
                return null;
            }

            var encapsulated = BerValue.ReadAll(fields[2].Content, 2);
            if (encapsulated.Count == 0 || encapsulated[0].Tag != Asn1Tag.ObjectIdentifier || (encapsulated.Count == 2 && encapsulated[1].Tag != Context(0)))
            {
                return null;
            }

            return new CmsLayout
            {
                HasTrailingData = contentInfo.Encoded.Length != file.Length,
                ContentInfo = contentInfo,
                ContentType = contentType,
                Wrapper = wrapper,
                SignedData = signedData,
                Version = fields[0],
                DigestAlgorithmSet = fields[1],
                DigestAlgorithms = BerValue.ReadAll(fields[1].Content, MaxValues),
                Encapsulated = fields[2],
                EncapsulatedType = encapsulated[0],
                Content = encapsulated.Count == 2 ? OctetsIn(encapsulated[1]) : null,
                CertificateSet = certificates,
                Certificates = certificates is null ? [] : BerValue.ReadAll(certificates.Content, MaxValues),
                RevocationSet = revocation,
                RevocationData = revocation is null ? [] : BerValue.ReadAll(revocation.Content, MaxValues),
                SignerSet = fields[^1],
                Signers = [.. BerValue.ReadAll(fields[^1].Content, MaxValues).Select(static s => CmsSignerLayout.Read(s, MaxValues))],
            };
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Puts encodings into a set: each in its place when the set is sorted as DER asks, else at the end. What stood there keeps
    /// its bytes and its order.
    /// </summary>
    /// <param name="existing">The elements of the set.</param>
    /// <param name="added">The new ones.</param>
    /// <returns>The elements now.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Merge(IReadOnlyList<BerValue> existing, IReadOnlyList<byte[]> added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);
        var merged = existing.Select(static e => e.Encoded).ToList();
        var isSorted = true;
        for (var i = 1; i < merged.Count && isSorted; i++)
        {
            isSorted = merged[i - 1].Span.SequenceCompareTo(merged[i].Span) <= 0;
        }

        foreach (var element in added)
        {
            var place = isSorted ? merged.FindIndex(m => m.Span.SequenceCompareTo(element) > 0) : -1;
            merged.Insert(place < 0 ? merged.Count : place, element);
        }

        return merged;
    }

    /// <summary>
    /// Whether a revocation entry is of another format than a list (an OCSP answer).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOtherRevocation(BerValue entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Tag == Context(1);
    }

    /// <summary>
    /// The version of the signed data as a number.
    /// </summary>
    /// <returns>The number, or <see langword="null"/> when it is none of the standard's.</returns>
    public int? VersionNumber() => Version.Content.Span is [var number] ? number : null;

    /// <summary>
    /// Whether the file names a digest algorithm among its own.
    /// </summary>
    /// <param name="oid">The identifier of the algorithm.</param>
    /// <returns>Whether it does.</returns>
    public bool NamesDigest(string oid) => DigestAlgorithms.Any(a => AlgorithmOf(a.Encoded) == oid);

    /// <summary>
    /// Writes the file with more in its sets.
    /// </summary>
    /// <param name="version">Another version, or <see langword="null"/> to keep it.</param>
    /// <param name="digestAlgorithms">The digest algorithms to add.</param>
    /// <param name="certificates">The certificates to add.</param>
    /// <param name="revocationData">The revocation entries to add.</param>
    /// <returns>The file.</returns>
    public byte[] With(byte[]? version, IReadOnlyList<byte[]> digestAlgorithms, IReadOnlyList<byte[]> certificates, IReadOnlyList<byte[]> revocationData)
        => Write(
            version ?? Version.Encoded,
            Extended(DigestAlgorithmSet, BerValue.SetTag, DigestAlgorithms, digestAlgorithms),
            Extended(CertificateSet, BerValue.FirstContextTag, Certificates, certificates),
            Extended(RevocationSet, BerValue.SecondContextTag, RevocationData, revocationData),
            SignerSet.Encoded);

    /// <summary>
    /// Writes the file with its signers in other encodings, in the same order.
    /// </summary>
    /// <param name="signers">The signers.</param>
    /// <returns>The file.</returns>
    public byte[] WithSigners(IReadOnlyList<byte[]> signers)
        => Write(Version.Encoded, DigestAlgorithmSet.Encoded, CertificateSet?.Encoded, RevocationSet?.Encoded, SignerSet.Around([.. signers.Select(static s => (ReadOnlyMemory<byte>)s)]));

    /// <summary>
    /// The identifier of an algorithm.
    /// </summary>
    /// <param name="algorithm">The encoding (<c>AlgorithmIdentifier</c>).</param>
    /// <returns>The identifier, or <see langword="null"/> when it cannot be read.</returns>
    internal static string? AlgorithmOf(ReadOnlyMemory<byte> algorithm)
    {
        try
        {
            return new AsnReader(algorithm, AsnEncodingRules.BER).ReadSequence().ReadObjectIdentifier();
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>
    /// A set with more elements.
    /// </summary>
    /// <param name="set">The set, or <see langword="null"/> when the file has none.</param>
    /// <param name="tag">The tag of a new set.</param>
    /// <param name="existing">Its elements.</param>
    /// <param name="added">The new ones.</param>
    /// <returns>The encoding of the set, or <see langword="null"/> when there still is none.</returns>
    private static ReadOnlyMemory<byte>? Extended(BerValue? set, byte tag, IReadOnlyList<BerValue> existing, IReadOnlyList<byte[]> added)
    {
        if (added.Count == 0)
        {
            return set?.Encoded;
        }

        var merged = Merge(existing, added);
        return set is null ? BerValue.Write(tag, isIndefinite: false, merged) : set.Around(merged);
    }

    /// <summary>
    /// The tag of a constructed value of a context number.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The tag.</returns>
    private static Asn1Tag Context(int number) => new(TagClass.ContextSpecific, number, isConstructed: true);

    /// <summary>
    /// Reads an object identifier.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The identifier.</returns>
    private static string OidOf(BerValue value) => new AsnReader(value.Encoded, AsnEncodingRules.BER).ReadObjectIdentifier();

    /// <summary>
    /// The bytes of the octet string inside an explicit tag, whole or in pieces.
    /// </summary>
    /// <param name="wrapper">The explicit tag.</param>
    /// <returns>The bytes.</returns>
    private static byte[] OctetsIn(BerValue wrapper)
    {
        var reader = new AsnReader(wrapper.Content, AsnEncodingRules.BER);
        var octets = reader.ReadOctetString();
        reader.ThrowIfNotEmpty();
        return octets;
    }

    /// <summary>
    /// Writes the file from its parts.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="digestAlgorithms">The set of the digest algorithms.</param>
    /// <param name="certificates">The set of the certificates, if any.</param>
    /// <param name="revocationData">The set of the revocation entries, if any.</param>
    /// <param name="signers">The set of the signers.</param>
    /// <returns>The file.</returns>
    private byte[] Write(ReadOnlyMemory<byte> version, ReadOnlyMemory<byte>? digestAlgorithms, ReadOnlyMemory<byte>? certificates, ReadOnlyMemory<byte>? revocationData, ReadOnlyMemory<byte> signers)
    {
        var parts = new List<ReadOnlyMemory<byte>> { version, digestAlgorithms ?? DigestAlgorithmSet.Encoded, Encapsulated.Encoded };
        if (certificates is { } certificateSet)
        {
            parts.Add(certificateSet);
        }

        if (revocationData is { } revocationSet)
        {
            parts.Add(revocationSet);
        }

        parts.Add(signers);
        return ContentInfo.Around([ContentType.Encoded, Wrapper.Around([SignedData.Around(parts)])]);
    }
}
