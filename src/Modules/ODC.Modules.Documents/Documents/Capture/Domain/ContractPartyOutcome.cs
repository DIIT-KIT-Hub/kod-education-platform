namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// Whether a contract names a counterparty of the document linked to it.
/// </summary>
public enum ContractPartyOutcome
{
    /// <summary>It does.</summary>
    Named = 1,

    /// <summary>It names others.</summary>
    NotNamed = 2,

    /// <summary>One of the two names nobody, or the reader does not see it.</summary>
    Unknown = 3,
}
