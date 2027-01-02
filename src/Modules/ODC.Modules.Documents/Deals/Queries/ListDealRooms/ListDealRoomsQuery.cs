using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRooms;

/// <summary>
/// The deal rooms the user is in, and those of the units whose deals they keep: narrowed by a part of the name and the
/// state, sorted by <c>name</c>, <c>created</c> or, by default, by what happened last.
/// </summary>
[NoPermission("the rooms the person is in; those of a unit need deals.manage there, which the query asks")]
public sealed record ListDealRoomsQuery : PageRequest, IQuery<PagedResult<DealRoomListItemDto>>
{
    /// <summary>
    /// Gets the state filter.
    /// </summary>
    public DealRoomState? State { get; init; }

    /// <summary>
    /// Gets a value indicating whether only the rooms the user is in are listed.
    /// </summary>
    public bool? IsMine { get; init; }
}
