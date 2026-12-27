namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// How a long-term copy is extended.
/// </summary>
public enum LongTermCopyForm
{
    /// <summary>
    /// A PDF with validation data and a document time-stamp added after its last byte (ETSI EN 319 142-1).
    /// </summary>
    PadesDocumentTimeStamp = 0,

    /// <summary>
    /// A CMS file whose every signer got an <c>archive-time-stamp-v3</c> (ETSI EN 319 122-1).
    /// </summary>
    CadesArchiveV3 = 1,
}
