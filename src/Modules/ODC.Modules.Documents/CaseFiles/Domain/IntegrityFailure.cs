namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// What a check of a kept document found wrong.
/// </summary>
public enum IntegrityFailure
{
    /// <summary>The storage has no file of the document.</summary>
    FileMissing,

    /// <summary>The file of the document is not the registered one.</summary>
    FileChanged,

    /// <summary>The storage has no file of a signature.</summary>
    SignatureMissing,

    /// <summary>The file of a signature is not the one that was verified.</summary>
    SignatureChanged,
}
