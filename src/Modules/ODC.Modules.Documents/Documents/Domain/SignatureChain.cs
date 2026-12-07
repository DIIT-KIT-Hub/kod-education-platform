namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// How the signatures of one document come together. In the cumulative formats every signer adds a signature to the file
/// signed before them, so the newest signature file holds all signatures of the document: one CAdES container (.p7s)
/// with several signers, one PDF with incremental signatures (PAdES), one ASiC container. XAdES has no append operation
/// in the signing library: its signatures are independent, each over the same document file.
/// </summary>
public static class SignatureChain
{
    /// <summary>
    /// The level of a route whose author chose none: with the data for long-term validation.
    /// </summary>
    public const string DefaultLevel = "B-LT";

    /// <summary>
    /// The packaging of a route whose author chose none: the signature file holds the data (CAdES only; the other
    /// formats always envelop it).
    /// </summary>
    public const SignaturePackaging DefaultPackaging = SignaturePackaging.Enveloped;

    /// <summary>
    /// How long a signer holds the turn to add the next signature; the others wait (see <see cref="Document.BeginSigning"/>).
    /// </summary>
    public static readonly TimeSpan TurnDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The signature levels a route may ask for (the ETSI baseline profiles the signing library makes).
    /// </summary>
    public static readonly IReadOnlyList<string> Levels = ["B-B", "B-T", "B-LT", "B-LTA"];

    /// <summary>
    /// The format of a route whose author chose none: PAdES keeps a PDF a PDF, any other file gets CAdES.
    /// </summary>
    /// <param name="pdf">Whether the document is a PDF.</param>
    /// <returns>The format.</returns>
    public static SignatureFormat DefaultFormat(bool pdf) => pdf ? SignatureFormat.PAdES : SignatureFormat.CAdES;

    /// <summary>
    /// Determines whether signatures of the format are added to one container.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <returns><see langword="true"/> for CAdES, PAdES, ASiC-S and ASiC-E.</returns>
    public static bool IsCumulative(SignatureFormat format) => format != SignatureFormat.XAdES;

    /// <summary>
    /// The packaging a format signs with: only CAdES and XAdES have a choice, the others always envelop the data.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The chosen packaging.</param>
    /// <returns>The packaging to sign with.</returns>
    public static SignaturePackaging PackagingOf(SignatureFormat format, SignaturePackaging packaging)
        => format is SignatureFormat.CAdES or SignatureFormat.XAdES ? packaging : SignaturePackaging.Enveloped;
}
