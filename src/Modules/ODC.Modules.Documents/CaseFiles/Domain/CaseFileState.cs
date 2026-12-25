namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// The state of a case.
/// </summary>
public enum CaseFileState
{
    /// <summary>Documents are filed into it.</summary>
    Open,

    /// <summary>It takes no new documents; its retention period runs.</summary>
    Closed,

    /// <summary>It was handed over to the archive; the cabinet keeps it read-only.</summary>
    Transferred,

    /// <summary>An approved act is being carried out: its documents are being destroyed.</summary>
    Destroying,

    /// <summary>Its documents were destroyed; what is left of each is a record.</summary>
    Destroyed,
}
