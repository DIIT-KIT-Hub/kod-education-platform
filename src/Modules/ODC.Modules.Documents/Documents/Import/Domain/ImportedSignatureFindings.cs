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
    /// Gets a value indicating whether the server confirmed that this very certificate signed these very bytes, whatever it
    /// found of the certificate itself.
    /// </summary>
    public bool IsConfirmed => Verdict != ImportVerdict.Invalid && Reason != ImportReason.NotConfirmed;
}
