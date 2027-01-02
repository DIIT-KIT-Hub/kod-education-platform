using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;

/// <summary>
/// Body of <c>PUT /api/v1/deal-rooms/{id}/members/{userId}</c>.
/// </summary>
/// <param name="Role">What the person does in the room.</param>
public sealed record DealRoomMemberRoleRequestDto([Display(Name = "Роль в угоді")][Required] DealRoomRole? Role);
