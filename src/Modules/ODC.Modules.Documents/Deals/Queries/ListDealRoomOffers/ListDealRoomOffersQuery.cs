using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;

/// <summary>
/// The files offered in a deal room.
/// </summary>
/// <param name="RoomId">The room.</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit; the handler checks it")]
public sealed record ListDealRoomOffersQuery(Guid RoomId) : IQuery<Result<DealRoomOffersDto>>;
