namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Life-cycle state of a document.
/// </summary>
public enum DocumentStatus
{
    /// <summary>The document is being prepared by its author.</summary>
    Draft = 0,

    /// <summary>The document is on its route: somebody still has to sign, approve or acknowledge it.</summary>
    InSigning = 1,

    /// <summary>The route is complete and every signer on it has signed the document.</summary>
    Signed = 2,

    /// <summary>A signer or an approver declined the document.</summary>
    Rejected = 3,

    /// <summary>The document was moved to the archive (out of the working lists, until it is restored).</summary>
    Archived = 4,

    /// <summary>The route is complete and had no signer: everyone asked approved or acknowledged the document.</summary>
    Approved = 5,

    /// <summary>The document was completed and its parties agreed to annul it; its signatures stay as evidence.</summary>
    Annulled = 6,
}
