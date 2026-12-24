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
}
