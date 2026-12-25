namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Where a document's route stands, as other modules see it.
/// </summary>
public enum DocumentSigningStage
{
    /// <summary>
    /// Not on a route (a draft, or archived).
    /// </summary>
    Other,

    /// <summary>
    /// On its route: waiting for somebody to sign, approve or acknowledge it.
    /// </summary>
    InSigning,

    /// <summary>
    /// Through its route and signed by every signer.
    /// </summary>
    Signed,

    /// <summary>
    /// Rejected by a signer or an approver.
    /// </summary>
    Rejected,

    /// <summary>
    /// Through a route without signers: approved or acknowledged by everyone asked.
    /// </summary>
    Approved,

    /// <summary>
    /// Through its route, then annulled by agreement of its parties.
    /// </summary>
    Annulled,
}
