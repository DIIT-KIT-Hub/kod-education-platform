namespace ODC.Modules.Documents.Deals.Queries.GetDealRoom;

/// <summary>
/// A counterparty of a deal room.
/// </summary>
/// <param name="Id">The counterparty.</param>
/// <param name="Name">Its name.</param>
public sealed record DealRoomCounterpartyDto(Guid Id, string Name);
