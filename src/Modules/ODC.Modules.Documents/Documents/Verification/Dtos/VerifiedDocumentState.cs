namespace ODC.Modules.Documents.Documents.Verification.Dtos;

/// <summary>
/// The state of a document as the public page tells it.
/// </summary>
public enum VerifiedDocumentState
{
    /// <summary>
    /// Everybody on the route signed: in force.
    /// </summary>
    Signed = 0,

    /// <summary>
    /// Approved by everybody on a route without signatures.
    /// </summary>
    Approved = 1,

    /// <summary>
    /// Some of the signatures are still awaited.
    /// </summary>
    InSigning = 2,

    /// <summary>
    /// Changed after somebody had signed and sent for signing again: the earlier signatures are annulled.
    /// </summary>
    SentAgain = 3,

    /// <summary>
    /// Refused, or taken back by its author for a correction.
    /// </summary>
    NotInForce = 4,

    /// <summary>
    /// Completed and moved to the archive: its signatures stand.
    /// </summary>
    Archived = 5,

    /// <summary>
    /// Moved to the archive before everybody signed.
    /// </summary>
    ArchivedUnfinished = 6,

    /// <summary>
    /// Completed, then annulled by agreement of its parties: it is no longer in force, though its signatures are genuine.
    /// </summary>
    Annulled = 7,
}
