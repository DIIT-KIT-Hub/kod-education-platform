namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What moved a document on along its route.
/// </summary>
public enum DocumentProgressStep
{
    /// <summary>
    /// The author sent it.
    /// </summary>
    Sent,

    /// <summary>
    /// A signer signed it.
    /// </summary>
    Signed,

    /// <summary>
    /// A participant approved it.
    /// </summary>
    Approved,

    /// <summary>
    /// A participant confirmed that they have read it.
    /// </summary>
    Acknowledged,

    /// <summary>
    /// A participant refused to sign or approve it.
    /// </summary>
    Refused,

    /// <summary>
    /// The author withdrew it.
    /// </summary>
    Withdrawn,

    /// <summary>
    /// Nobody decided anything, but it waits for other people now: a substitute stands in for an absent participant (or no
    /// longer does), another person was put in place of one, or somebody was found for a position or a group.
    /// </summary>
    HandedOver,

    /// <summary>
    /// The seal of the organization was put on it.
    /// </summary>
    Sealed,
}
