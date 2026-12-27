using System.Security.Cryptography;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A digest an archive time-stamp is computed with: SHA-2 of the server itself, or a national one the provider's library
/// computes.
/// </summary>
/// <param name="Oid">The identifier of the algorithm.</param>
/// <param name="HashAsync">Computes it; <see langword="null"/> when it cannot be computed now.</param>
internal sealed record ArchiveDigest(string Oid, Func<ReadOnlyMemory<byte>, CancellationToken, Task<byte[]?>> HashAsync)
{
    /// <summary>
    /// The digest of SHA-2 with an identifier.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <returns>The digest, or <see langword="null"/> for another algorithm.</returns>
    public static ArchiveDigest? Sha2(string oid) => oid switch
    {
        Oids.Sha256 => new ArchiveDigest(oid, static (data, _) => Task.FromResult<byte[]?>(SHA256.HashData(data.Span))),
        Oids.Sha384 => new ArchiveDigest(oid, static (data, _) => Task.FromResult<byte[]?>(SHA384.HashData(data.Span))),
        Oids.Sha512 => new ArchiveDigest(oid, static (data, _) => Task.FromResult<byte[]?>(SHA512.HashData(data.Span))),
        _ => null,
    };

    /// <summary>
    /// A national digest of the provider's library.
    /// </summary>
    /// <param name="oid">The identifier.</param>
    /// <param name="national">The library.</param>
    /// <param name="priority">Whose turn comes first there.</param>
    /// <returns>The digest.</returns>
    public static ArchiveDigest National(string oid, INationalSignatures national, NationalSignaturePriority priority)
        => new(oid, (data, cancellationToken) => national.HashAsync(oid, DocumentSignatureVerifier.Bytes(data), priority, cancellationToken));
}
