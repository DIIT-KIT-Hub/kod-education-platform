namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// Why a signature made outside the cabinet is not simply valid.
/// </summary>
public enum ImportReason
{
    /// <summary>
    /// Nothing is wrong with it.
    /// </summary>
    None = 0,

    /// <summary>
    /// The certificate was not in force at the time it is judged at, and nothing proves that the signature is older.
    /// </summary>
    NotInForce = 1,

    /// <summary>
    /// The certificate's issuer is not in the current trust list.
    /// </summary>
    UnknownIssuer = 2,

    /// <summary>
    /// The certificate is revoked now; whether it was when the signature was made, the server cannot tell.
    /// </summary>
    Revoked = 3,

    /// <summary>
    /// The provider did not tell the certificate's status.
    /// </summary>
    StatusUnknown = 4,

    /// <summary>
    /// The server could not check the signature's value itself (an old algorithm, a provider the library does not know).
    /// </summary>
    NotConfirmed = 5,

    /// <summary>
    /// The certificate is not a qualified one.
    /// </summary>
    NotQualified = 6,

    /// <summary>
    /// The certificate was issued for something else than signatures and seals.
    /// </summary>
    NotForSigning = 7,

    /// <summary>
    /// The file was changed after this signature: it is right for an earlier version of the file only.
    /// </summary>
    ChangedLater = 8,

    /// <summary>
    /// It does not match the file or the certificate's key.
    /// </summary>
    DoesNotMatch = 9,
}
