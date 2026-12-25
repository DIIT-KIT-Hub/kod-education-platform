using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A signature of a file signed outside the cabinet and what the server says of it.
/// </summary>
/// <param name="Certificate">The certificate that signed; its taxpayer number is masked but for the last four digits.</param>
/// <param name="IsSeal">Whether the certificate is one of an electronic seal.</param>
/// <param name="Level">The level found in the signature, if it was read.</param>
/// <param name="SignedAt">The signing time, if the signature tells one.</param>
/// <param name="TimeSource">Where that time comes from.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">Why the verdict is not simply "valid".</param>
internal sealed record InspectedSignature(
    SignerCertificate Certificate,
    bool IsSeal,
    string? Level,
    DateTimeOffset? SignedAt,
    ImportTimeSource TimeSource,
    ImportVerdict Verdict,
    ImportReason Reason)
{
    /// <summary>
    /// Gets a value indicating whether the server confirmed that the signature matches the file: a file without one such
    /// signature is not taken.
    /// </summary>
    public bool IsConfirmed => Verdict != ImportVerdict.Invalid && Reason != ImportReason.NotConfirmed;
}
