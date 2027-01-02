namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;

/// <summary>
/// The files offered in a deal room.
/// </summary>
/// <param name="Items">The files: those that wait first, then the newest decisions.</param>
/// <param name="CanOffer">Whether the user may offer a file now.</param>
public sealed record DealRoomOffersDto(IReadOnlyList<DealRoomOfferDto> Items, bool CanOffer);
