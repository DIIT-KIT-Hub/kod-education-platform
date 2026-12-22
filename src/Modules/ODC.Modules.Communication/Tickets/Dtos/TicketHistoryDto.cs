namespace ODC.Modules.Communication.Tickets.Dtos;

/// <summary>
/// A part of the history of a request.
/// </summary>
/// <param name="Messages">The entries, oldest first.</param>
/// <param name="HasEarlier">Whether the request has entries before these.</param>
public sealed record TicketHistoryDto(IReadOnlyList<TicketMessageDto> Messages, bool HasEarlier);
