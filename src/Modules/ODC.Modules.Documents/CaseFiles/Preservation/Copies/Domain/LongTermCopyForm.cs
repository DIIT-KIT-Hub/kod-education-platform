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

    /// <summary>
    /// An XML file whose every signature got an <c>xadesv141:ArchiveTimeStamp</c> (ETSI EN 319 132-1).
    /// </summary>
    XadesArchiveTimeStamp = 2,

    /// <summary>
    /// An ASiC container whose XAdES signatures inside each got an <c>xadesv141:ArchiveTimeStamp</c> (ETSI EN 319 162-1).
    /// </summary>
    AsicXadesArchiveTimeStamp = 3,

    /// <summary>
    /// An ASiC-S container whose CAdES signatures inside each got an <c>archive-time-stamp-v3</c> (ETSI EN 319 162-1).
    /// </summary>
    AsicCadesArchiveV3 = 4,
}
