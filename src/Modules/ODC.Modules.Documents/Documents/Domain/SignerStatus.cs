namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Decision state of a single participant of a route.
/// </summary>
public enum SignerStatus
{
    /// <summary>The participant has not acted yet (or their stage has not opened).</summary>
    Pending = 0,

    /// <summary>The signer signed the document.</summary>
    Signed = 1,

    /// <summary>The signer declined to sign, or the approver to approve.</summary>
    Rejected = 2,

    /// <summary>The approver agreed with the document.</summary>
    Approved = 3,

    /// <summary>The participant confirmed that they have read the document.</summary>
    Acknowledged = 4,

    /// <summary>The document reached a participant who is only told of it.</summary>
    Informed = 5,

    /// <summary>Another member of the group (or holder of the position) the step was addressed to acted first.</summary>
    Superseded = 6,
}
