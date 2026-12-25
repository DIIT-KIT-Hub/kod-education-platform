namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// What a file an evidence record covers is.
/// </summary>
public enum EvidenceObjectKind
{
    /// <summary>The file of a document.</summary>
    Document,

    /// <summary>The file of a signature.</summary>
    Signature,

    /// <summary>The file an imported document was received in, with the signatures it carries.</summary>
    Received,
}
