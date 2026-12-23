using ODC.Modules.Communication.Tickets.Options;

namespace ODC.Modules.Communication.Tickets.Services;

/// <summary>
/// The names of the rate limit policies of the requests to the support.
/// </summary>
internal static class TicketRateLimitPolicies
{
    /// <summary>
    /// The messages in the requests to the support: at most <see cref="TicketRateLimitOptions.TicketMessages"/> per person
    /// in a minute.
    /// </summary>
    public const string TicketMessages = "ticket-messages";

    /// <summary>
    /// The new requests to the support: every one is an e-mail to every handler. At most
    /// <see cref="TicketRateLimitOptions.Tickets"/> per person in an hour and
    /// <see cref="TicketRateLimitOptions.TicketsPerDay"/> in a day.
    /// </summary>
    public const string Tickets = "tickets";
}
