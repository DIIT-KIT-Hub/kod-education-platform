using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Communication.Tickets.Options;

/// <summary>
/// The rate limits of the requests to the support, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class TicketRateLimitOptions
{
    /// <summary>
    /// Gets or sets the new requests to the support per person in an hour: every one is an e-mail to every handler (audit
    /// RATE-10).
    /// </summary>
    [Range(1, 10_000)]
    public int Tickets { get; set; } = 10;

    /// <summary>
    /// Gets or sets the new requests to the support per person in a day.
    /// </summary>
    [Range(1, 100_000)]
    public int TicketsPerDay { get; set; } = 30;

    /// <summary>
    /// Gets or sets the messages in the requests to the support per person in a minute.
    /// </summary>
    [Range(1, 10_000)]
    public int TicketMessages { get; set; } = 20;
}
