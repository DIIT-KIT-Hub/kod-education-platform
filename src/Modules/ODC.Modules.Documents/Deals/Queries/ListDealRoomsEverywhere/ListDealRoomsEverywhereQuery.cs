using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;

/// <summary>
/// The deal rooms the user is in, of every organization they work or take part in.
/// </summary>
[NoPermission("the rooms the person is in themselves")]
public sealed record ListDealRoomsEverywhereQuery : IQuery<IReadOnlyList<DealRoomPlaceDto>>;
