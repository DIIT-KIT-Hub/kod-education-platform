namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The names of the rate limit policies of the deal rooms.
/// </summary>
internal static class DealRoomRateLimitPolicies
{
    /// <summary>
    /// Creating, changing, closing and opening rooms.
    /// </summary>
    public const string Rooms = "deal-rooms";

    /// <summary>
    /// Adding, changing and taking out the people of rooms.
    /// </summary>
    public const string Members = "deal-room-members";

    /// <summary>
    /// Adding, changing and taking out the documents of rooms.
    /// </summary>
    public const string Documents = "deal-room-documents";

    /// <summary>
    /// Offering files.
    /// </summary>
    public const string Offers = "deal-room-offers";
}
