namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The part of a signed PDF a verdict of <see cref="PdfInspection"/> is about.
/// </summary>
internal enum PdfPart
{
    /// <summary>The incremental update that adds the new signature.</summary>
    Signature,

    /// <summary>The validation data after the bytes a signature or a document time-stamp covers.</summary>
    ValidationData,

    /// <summary>The update that adds a document time-stamp (PAdES B-LTA).</summary>
    TimeStamp,

    /// <summary>A signature after the new one: a second signer.</summary>
    Signers,
}
