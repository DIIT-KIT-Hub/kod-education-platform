using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomState;

/// <summary>
/// Body of <c>PUT /api/v1/deal-rooms/{id}/state</c>.
/// </summary>
/// <param name="State">The state.</param>
/// <param name="Revision">The revision of the room that was shown.</param>
public sealed record DealRoomStateRequestDto(
    [Display(Name = "Стан угоди")][Required] DealRoomState? State,
    [Display(Name = "Версія запису")][Required] string? Revision);
