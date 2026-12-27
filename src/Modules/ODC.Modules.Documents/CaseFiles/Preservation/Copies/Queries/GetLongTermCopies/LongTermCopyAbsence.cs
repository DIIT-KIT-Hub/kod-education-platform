namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// Why a document has no long-term copy.
/// </summary>
public enum LongTermCopyAbsence
{
    /// <summary>The operator did not turn the copies on.</summary>
    Off = 0,

    /// <summary>The document has no signature the server verified.</summary>
    NotSigned = 1,

    /// <summary>The document was signed elsewhere and imported.</summary>
    Imported = 2,

    /// <summary>The cabinet does not extend signatures of this format.</summary>
    FormatNotSupported = 3,

    /// <summary>The document lies in no case, or its case is not closed.</summary>
    CaseNotClosed = 4,

    /// <summary>The case is being destroyed.</summary>
    CaseInDestruction = 5,

    /// <summary>The case is kept until it is no longer needed: nobody knows whether a copy will be.</summary>
    RetentionUndecided = 6,

    /// <summary>The copy waits for its turn.</summary>
    Pending = 7,
}
