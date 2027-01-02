using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A signature of a certificate issued in the EU that the cabinet verified, with what its trust rests on.
/// </summary>
/// <param name="Signature">The verified signature (<see cref="Documents.Domain.SignatureCheck.European"/>).</param>
/// <param name="Finding">The conclusion of the validation tool about it, in the tool's own terms.</param>
/// <param name="ListsAt">The moment of the trusted lists that conclusion rests on.</param>
internal sealed record EuropeanVerification(VerifiedSignature Signature, EuropeanFinding Finding, DateTimeOffset ListsAt)
{
    /// <summary>
    /// What the audit trail says of the conclusion: the tool, its words and the moment of the lists.
    /// </summary>
    /// <returns>The text.</returns>
    public string Describe() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"EU DSS: {EuropeanTrust.WordsOf(Finding)}; trusted lists of {ListsAt.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}");
}
