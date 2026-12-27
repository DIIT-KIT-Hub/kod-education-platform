namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Why a file got no archive time-stamps.
/// </summary>
internal enum CadesArchiveRefusal
{
    /// <summary>The file is no CMS signature with signed attributes, or something follows it.</summary>
    Unreadable,

    /// <summary>The signature is detached and its document was not given.</summary>
    DocumentMissing,

    /// <summary>The document is not the one the signatures sign.</summary>
    OtherDocument,

    /// <summary>The file holds an earlier archival form, whose validation data must stay as it is.</summary>
    OlderForm,

    /// <summary>The file has too many signers or archive time-stamps.</summary>
    TooMany,

    /// <summary>A certificate, a revocation list or an OCSP answer to add cannot be read.</summary>
    MaterialInvalid,

    /// <summary>The digest cannot be computed now.</summary>
    DigestUnavailable,

    /// <summary>No time-stamp was given.</summary>
    StampUnavailable,

    /// <summary>The time-stamp given is not one of the digest asked for.</summary>
    StampInvalid,
}
