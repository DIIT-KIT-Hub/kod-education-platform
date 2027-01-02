using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Deals.Options;

/// <summary>
/// The rate limits of the deal rooms, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class DealRoomRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person creates, changes, closes and opens rooms.
    /// </summary>
    [Range(1, 10_000)]
    public int DealRooms { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many times an hour one person adds, changes and takes out people of rooms.
    /// </summary>
    [Range(1, 10_000)]
    public int DealRoomMembers { get; set; } = 240;

    /// <summary>
    /// Gets or sets how many times an hour one person adds, changes and takes out documents of rooms.
    /// </summary>
    [Range(1, 10_000)]
    public int DealRoomDocuments { get; set; } = 600;

    /// <summary>
    /// Gets or sets how many files an hour one person offers in rooms.
    /// </summary>
    [Range(1, 10_000)]
    public int DealRoomOffers { get; set; } = 60;
}
