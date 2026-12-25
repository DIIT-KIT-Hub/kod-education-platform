namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// The actions the current user may perform on a document. Those of a document with annexes are about all of them, except
/// the signature: every document is signed by itself. An annex has no action of its own but that one.
/// </summary>
/// <param name="CanEdit">Change the details, the route or the file (author; draft or rejected).</param>
/// <param name="CanSubmit">Send along the route.</param>
/// <param name="CanWithdraw">Return to drafts.</param>
/// <param name="CanSign">Sign this very document now (its annexes tell the same of themselves).</param>
/// <param name="CanReject">Decline to sign (or to put the seal) now.</param>
/// <param name="CanApprove">Approve, or decline to approve, now.</param>
/// <param name="CanAcknowledge">Confirm now that they have read the document.</param>
/// <param name="CanArchive">Move to the archive.</param>
/// <param name="CanRestore">Take back from the archive.</param>
/// <param name="CanDelete">Delete.</param>
/// <param name="CanMoveDeadline">Move the deadline of the current stage.</param>
/// <param name="CanSeal">Put the seal of the organization on this very document now.</param>
/// <param name="CanAnnul">Ask the parties to annul the completed document.</param>
public sealed record DocumentActionsDto(
    bool CanEdit,
    bool CanSubmit,
    bool CanWithdraw,
    bool CanSign,
    bool CanReject,
    bool CanApprove,
    bool CanAcknowledge,
    bool CanArchive,
    bool CanRestore,
    bool CanDelete,
    bool CanMoveDeadline,
    bool CanSeal = false,
    bool CanAnnul = false);
