using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoom;

/// <summary>
/// Opens a deal room.
/// </summary>
/// <param name="Id">The room.</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit; the handler checks it")]
public sealed record GetDealRoomQuery(Guid Id) : IQuery<Result<DealRoomDto>>;
