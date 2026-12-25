using System.Security.Cryptography;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The digests of the evidence records: their names in the settings, their identifiers and their work. Only SHA-2: the
/// national digests are computed and their time-stamps verified by the provider's library alone, which names neither the
/// authority's certificate nor its end, and both decide the next renewal.
/// </summary>
internal static class EvidenceDigests
{
    /// <summary>
    /// Every digest, the weaker before the stronger.
    /// </summary>
    public static readonly IReadOnlyList<EvidenceDigest> All = [EvidenceDigest.Sha256, EvidenceDigest.Sha384, EvidenceDigest.Sha512];

    /// <summary>
    /// Reads the name of a digest in the settings.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The digest it means.</returns>
    public static EvidenceDigest Parse(string name) => name switch
    {
        "SHA-256" => EvidenceDigest.Sha256,
        "SHA-384" => EvidenceDigest.Sha384,
        "SHA-512" => EvidenceDigest.Sha512,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "An unknown digest."),
    };

    /// <summary>
    /// The object identifier of a digest.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <returns>The identifier.</returns>
    public static string OidOf(EvidenceDigest digest) => digest switch
    {
        EvidenceDigest.Sha256 => Oids.Sha256,
        EvidenceDigest.Sha384 => Oids.Sha384,
        EvidenceDigest.Sha512 => Oids.Sha512,
        _ => throw new ArgumentOutOfRangeException(nameof(digest), digest, "An unknown digest."),
    };

    /// <summary>
    /// The digest an object identifier names.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>The digest, or <see langword="null"/> for one the records do not use.</returns>
    public static EvidenceDigest? Of(string oid) => oid switch
    {
        Oids.Sha256 => EvidenceDigest.Sha256,
        Oids.Sha384 => EvidenceDigest.Sha384,
        Oids.Sha512 => EvidenceDigest.Sha512,
        _ => null,
    };

    /// <summary>
    /// The name .NET knows a digest by.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <returns>The name.</returns>
    public static HashAlgorithmName NameOf(EvidenceDigest digest) => digest switch
    {
        EvidenceDigest.Sha256 => HashAlgorithmName.SHA256,
        EvidenceDigest.Sha384 => HashAlgorithmName.SHA384,
        EvidenceDigest.Sha512 => HashAlgorithmName.SHA512,
        _ => throw new ArgumentOutOfRangeException(nameof(digest), digest, "An unknown digest."),
    };

    /// <summary>
    /// Computes the digest of bytes.
    /// </summary>
    /// <param name="digest">The digest to use.</param>
    /// <param name="data">The bytes.</param>
    /// <returns>Their digest.</returns>
    public static byte[] Hash(EvidenceDigest digest, ReadOnlySpan<byte> data) => CryptographicOperations.HashData(NameOf(digest), data);
}
