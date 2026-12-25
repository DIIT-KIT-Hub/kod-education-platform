namespace ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

/// <summary>
/// What a verification of an evidence record found wrong.
/// </summary>
public enum EvidenceProblem
{
    /// <summary>A file the record covers is lost.</summary>
    FileMissing,

    /// <summary>A file the record covers is not the registered one.</summary>
    FileChanged,

    /// <summary>The files are not those the record covers.</summary>
    FilesDiffer,

    /// <summary>The record cannot be read, or its stamps do not follow one another.</summary>
    RecordDamaged,

    /// <summary>A time-stamp does not verify.</summary>
    StampInvalid,

    /// <summary>A time-stamp was renewed after its authority's certificate had ended.</summary>
    RenewedTooLate,

    /// <summary>The trust list does not vouch for the authority of a time-stamp.</summary>
    AuthorityUntrusted,

    /// <summary>Whether the certificate of the newest stamp's authority was revoked could not be learned.</summary>
    StatusUnknown,
}
