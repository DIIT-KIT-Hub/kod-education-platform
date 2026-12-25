namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// What the server can say of a signature that was made outside the cabinet. It is never the check of a signature made here
/// (<see cref="Documents.Domain.SignatureCheck"/>): nobody asked this signer, and no account stands behind the signature.
/// </summary>
public enum ImportVerdict
{
    /// <summary>
    /// Right, by a certificate of a listed provider that was in force at a time a verified time-stamp proves and is not
    /// known to be revoked.
    /// </summary>
    Valid = 0,

    /// <summary>
    /// Right, by a trusted certificate that was in force and not revoked at the check; nothing proves when it was made.
    /// </summary>
    ValidNoTimeProof = 1,

    /// <summary>
    /// The server cannot settle it; the reason tells what is missing (<see cref="ImportReason"/>).
    /// </summary>
    Indeterminate = 2,

    /// <summary>
    /// It does not match the file or the certificate's key.
    /// </summary>
    Invalid = 3,
}
