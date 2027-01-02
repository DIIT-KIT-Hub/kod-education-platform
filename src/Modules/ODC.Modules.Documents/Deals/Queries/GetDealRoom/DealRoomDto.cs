using ODC.Modules.Documents.Deals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.GetDealRoom;

/// <summary>
/// A deal room.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">What the deal is about.</param>
/// <param name="State">Where it is in its life.</param>
/// <param name="UnitName">The unit that leads the deal.</param>
/// <param name="CreatedBy">Who created it.</param>
/// <param name="CreatedAt">When.</param>
/// <param name="ClosedAt">When it was closed.</param>
/// <param name="Counterparties">Its counterparties; none for a guest.</param>
/// <param name="ChatId">Its chat; <see langword="null"/> for whoever is not in the room.</param>
/// <param name="MyRole">What the user does in it; <see langword="null"/> for whoever only keeps the deals of its unit.</param>
/// <param name="JoinedAt">Since when the user is in it: they are shown nothing that happened before.</param>
/// <param name="CanLead">Whether the user changes the room, its people and its documents.</param>
/// <param name="IsGuest">Whether the user takes part as a guest of the organization.</param>
/// <param name="Revision">The revision a change names; only for whoever may change it.</param>
public sealed record DealRoomDto(
    Guid Id,
    string Name,
    string? Description,
    DealRoomState State,
    string UnitName,
    UserRefDto CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<DealRoomCounterpartyDto> Counterparties,
    Guid? ChatId,
    DealRoomRole? MyRole,
    DateTimeOffset? JoinedAt,
    bool CanLead,
    bool IsGuest,
    string? Revision);
