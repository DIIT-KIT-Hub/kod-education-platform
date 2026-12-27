namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// Why there is no long-term copy of a signature, or why it was not renewed.
/// </summary>
public enum LongTermCopyFailure
{
    /// <summary>
    /// The time-stamping authority does not answer.
    /// </summary>
    AuthorityUnavailable = 0,

    /// <summary>
    /// The host of the authority is not one the signing may contact.
    /// </summary>
    AuthorityNotAllowed = 1,

    /// <summary>
    /// The authority refused to stamp.
    /// </summary>
    AuthorityRefused = 2,

    /// <summary>
    /// The token does not stamp what was asked for, or its signature is not valid.
    /// </summary>
    StampInvalid = 3,

    /// <summary>
    /// The trust list does not vouch for the authority, or for a certificate of the file.
    /// </summary>
    AuthorityUntrusted = 4,

    /// <summary>
    /// Whether a certificate is in force could not be learned.
    /// </summary>
    StatusUnknown = 5,

    /// <summary>
    /// A certificate of the signature or of a time-stamp was revoked: a person decides what comes next.
    /// </summary>
    CertificateRevoked = 6,

    /// <summary>
    /// The signature holds no validation data of a certificate, and the server cannot get them (a national algorithm).
    /// </summary>
    DataMissing = 7,

    /// <summary>
    /// The certificate of the newest time-stamp ended before the copy was renewed.
    /// </summary>
    Lapsed = 8,

    /// <summary>
    /// The stored signature file, or the document a detached signature signs, is lost or changed.
    /// </summary>
    OriginalDamaged = 9,

    /// <summary>
    /// The structure of the file does not let it be extended.
    /// </summary>
    Unreadable = 10,

    /// <summary>
    /// The PDF is encrypted.
    /// </summary>
    Encrypted = 11,

    /// <summary>
    /// The file is larger than the settings allow.
    /// </summary>
    TooLarge = 12,

    /// <summary>
    /// The file holds as many time-stamps or revisions as can be read, or has more signers than time-stamps are allowed a day.
    /// </summary>
    LimitReached = 13,

    /// <summary>
    /// The extended file did not pass the server's own check and was not kept.
    /// </summary>
    CheckFailed = 14,

    /// <summary>
    /// The case is kept no longer than the signature can be verified as it is.
    /// </summary>
    NotNeeded = 15,
}
