namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// The digest an evidence record is built with, the weaker before the stronger.
/// </summary>
public enum EvidenceDigest
{
    /// <summary>SHA-256.</summary>
    Sha256,

    /// <summary>SHA-384.</summary>
    Sha384,

    /// <summary>SHA-512.</summary>
    Sha512,
}
