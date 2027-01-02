using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.CreateDealRoom;

/// <summary>
/// Body of <c>POST /api/v1/deal-rooms</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Description">What the deal is about.</param>
/// <param name="OrganizationUnitId">The unit that leads the deal (none: that of the user's position).</param>
/// <param name="CounterpartyIds">The counterparties of the directory.</param>
public sealed record CreateDealRoomRequestDto(
    [Display(Name = "Назва угоди")][Required][MaxLength(DealRoom.NameMaxLength)] string Name,
    [Display(Name = "Опис угоди")][MaxLength(DealRoom.DescriptionMaxLength)] string? Description = null,
    Guid? OrganizationUnitId = null,
    [Display(Name = "Контрагенти")][MaxLength(DealRoom.MaxCounterparties)] IReadOnlyList<Guid>? CounterpartyIds = null);
