namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// Why the last attempt to stamp a case came to nothing.
/// </summary>
public enum EvidenceFailure
{
    /// <summary>The time-stamping authority did not answer.</summary>
    AuthorityUnavailable,

    /// <summary>The address of the authority is not one the cabinet may contact.</summary>
    AuthorityNotAllowed,

    /// <summary>The authority refused the request.</summary>
    AuthorityRefused,

    /// <summary>What the authority sent is no valid time-stamp of this request.</summary>
    StampInvalid,

    /// <summary>The trust list does not vouch for the certificate of the authority.</summary>
    AuthorityUntrusted,

    /// <summary>Whether the certificate of the authority was revoked could not be learned.</summary>
    StatusUnknown,

    /// <summary>A file of a document or a signature is lost or changed (told by the check of the stored files).</summary>
    FileDamaged,

    /// <summary>The received file of an imported document is lost or changed.</summary>
    ReceivedFileDamaged,

    /// <summary>The kept evidence record cannot be read.</summary>
    RecordDamaged,
}
