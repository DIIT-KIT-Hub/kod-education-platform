using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;

/// <summary>
/// Body of <c>PUT /api/v1/deal-rooms/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Description">What the deal is about.</param>
/// <param name="CounterpartyIds">The counterparties; they replace the former ones.</param>
/// <param name="Revision">The revision of the room the change was made from.</param>
public sealed record UpdateDealRoomRequestDto(
    [Display(Name = "Назва угоди")][Required][MaxLength(DealRoom.NameMaxLength)] string Name,
    [Display(Name = "Опис угоди")][MaxLength(DealRoom.DescriptionMaxLength)] string? Description,
    [Display(Name = "Контрагенти")][MaxLength(DealRoom.MaxCounterparties)] IReadOnlyList<Guid>? CounterpartyIds,
    [Display(Name = "Версія запису")][Required] string? Revision);
