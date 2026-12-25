using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// The signature every signer of a route makes, as the author chose it.
/// </summary>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging (a choice of CAdES only; the other formats envelop the data).</param>
/// <param name="Level">The signature level (B-B, B-T, B-LT or B-LTA).</param>
/// <param name="International">Whether the route is for recipients in the EU: only an ECDSA or RSA key signs.</param>
public sealed record SignatureProfileDto(SignatureFormat Format, SignaturePackaging Packaging, string Level, bool International = false)
{
    /// <summary>
    /// Reads the profile of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The profile.</returns>
    public static SignatureProfileDto Of(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new SignatureProfileDto(document.SignatureFormat, document.SignaturePackaging, document.SignatureLevel, document.SignatureInternational);
    }

    /// <summary>
    /// Reads the profile of a document as it was sent.
    /// </summary>
    /// <param name="version">The sent version.</param>
    /// <returns>The profile.</returns>
    public static SignatureProfileDto Of(SentVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new SignatureProfileDto(version.SignatureFormat, version.SignaturePackaging, version.SignatureLevel, version.SignatureInternational);
    }
}
