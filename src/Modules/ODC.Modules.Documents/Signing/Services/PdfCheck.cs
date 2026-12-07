namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The verdict on what follows the signed version of a PDF.
/// </summary>
internal enum PdfCheck
{
    /// <summary>It changes nothing the signed version shows.</summary>
    Accepted,

    /// <summary>It changes more than the rules allow.</summary>
    Changed,

    /// <summary>Its structure cannot be read through its cross-reference (or the signed version's cannot).</summary>
    Malformed,

    /// <summary>It goes beyond a limit of <see cref="PdfLimits"/>.</summary>
    TooComplex,

    /// <summary>The server was too busy with other PDFs to check it (<see cref="PdfInspection"/>).</summary>
    Busy,
}
