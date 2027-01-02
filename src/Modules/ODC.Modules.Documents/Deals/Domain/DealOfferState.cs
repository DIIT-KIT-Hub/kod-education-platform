namespace ODC.Modules.Documents.Deals.Domain;

/// <summary>
/// What became of a file offered in a deal room.
/// </summary>
public enum DealOfferState
{
    /// <summary>
    /// Nobody decided on it yet.
    /// </summary>
    Pending,

    /// <summary>
    /// A lead made a document of it.
    /// </summary>
    Accepted,

    /// <summary>
    /// A lead refused it.
    /// </summary>
    Declined,
}
