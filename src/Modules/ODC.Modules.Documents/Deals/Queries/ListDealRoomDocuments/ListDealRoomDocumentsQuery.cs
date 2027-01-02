using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;

/// <summary>
/// The documents of a deal room, those of them the user sees.
/// </summary>
/// <param name="RoomId">The room.</param>
[NoPermission("the members of the room and whoever keeps the deals of its unit, each only the documents they see; the handler checks it")]
public sealed record ListDealRoomDocumentsQuery(Guid RoomId) : IQuery<Result<DealRoomDocumentsDto>>;
