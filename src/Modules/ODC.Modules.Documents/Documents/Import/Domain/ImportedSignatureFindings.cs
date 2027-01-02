using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// What the server found in one signature made elsewhere.
/// </summary>
/// <param name="Certificate">The certificate; the taxpayer number only by its last digits.</param>
/// <param name="IsSeal">Whether it is an electronic seal.</param>
/// <param name="Level">The level, if it could be told.</param>
/// <param name="SignedAt">The time of signing, if the file tells one.</param>
/// <param name="TimeSource">What tells that time.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">Why it is not simply valid.</param>
public sealed record ImportedSignatureFindings(
    SignerCertificate Certificate,
    bool IsSeal,
    string? Level,
    DateTimeOffset? SignedAt,
    ImportTimeSource TimeSource,
    ImportVerdict Verdict,
    ImportReason Reason)
{
    /// <summary>
    /// Gets the SHA-256 of the signature's value (lower-case hexadecimal), by which a tool outside the cabinet names the same
    /// signature; <see langword="null"/> when it could not be read. It is not kept.
    /// </summary>
    public string? ValueSha256 { get; init; }

    /// <summary>
    /// Gets a value indicating whether the signature is one to check by the trusted lists of the EU: the cabinet confirmed that the
    /// certificate signed these bytes, by ECDSA or RSA with SHA-2, and the Ukrainian list does not name its issuer. Whatever
    /// rests on the national algorithms and is not trusted is <see cref="ImportReason.NotConfirmed"/>, never this.
    /// </summary>
    public bool AsksEuropeanLists => Reason == ImportReason.UnknownIssuer;

    /// <summary>
    /// Gets a value indicating whether the server confirmed that this very certificate signed these very bytes, whatever it
    /// found of the certificate itself.
    /// </summary>
    public bool IsConfirmed => Verdict != ImportVerdict.Invalid && Reason != ImportReason.NotConfirmed;
}
