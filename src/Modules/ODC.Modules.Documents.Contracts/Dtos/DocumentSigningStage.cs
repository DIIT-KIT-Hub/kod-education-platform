namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// The stage of a document's signing, as other modules see it.
/// </summary>
public enum DocumentSigningStage
{
    /// <summary>
    /// Not on a route (a draft, or archived).
    /// </summary>
    Other,

    /// <summary>
    /// Waiting for signatures.
    /// </summary>
    InSigning,

    /// <summary>
    /// Signed by everyone.
    /// </summary>
    Signed,

    /// <summary>
    /// Rejected by a signer.
    /// </summary>
    Rejected,
}
