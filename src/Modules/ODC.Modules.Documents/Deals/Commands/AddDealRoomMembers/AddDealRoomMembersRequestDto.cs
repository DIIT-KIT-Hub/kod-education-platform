using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;

/// <summary>
/// Body of <c>POST /api/v1/deal-rooms/{id}/members</c>.
/// </summary>
/// <param name="UserIds">The people.</param>
/// <param name="Role">What they do in the room (none: a member).</param>
public sealed record AddDealRoomMembersRequestDto(
    [Display(Name = "Учасники угоди")][Required][MinLength(1)][MaxLength(DealRoom.MaxMembers)] IReadOnlyList<Guid> UserIds,
    DealRoomRole? Role = null);
