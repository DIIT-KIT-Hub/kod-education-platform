namespace ODC.Modules.Documents.Documents.External.Domain;

/// <summary>
/// Where the invitation of a person without an account stands.
/// </summary>
public enum ExternalInvitationState
{
    /// <summary>
    /// Made; the person has not shown their key yet.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// The person proved with their key who they are and may see the document.
    /// </summary>
    Identified = 1,

    /// <summary>
    /// The person signed.
    /// </summary>
    Signed = 2,

    /// <summary>
    /// The person refused to sign.
    /// </summary>
    Refused = 3,

    /// <summary>
    /// Ended before a decision: by the author, by a change of the document, or after too many wrong keys.
    /// </summary>
    Revoked = 4,

    /// <summary>
    /// Ran out of time.
    /// </summary>
    Expired = 5,
}
