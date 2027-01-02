using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;

/// <summary>
/// Body of <c>POST /api/v1/deal-rooms/{id}/offers/{offerId}/acceptance</c>.
/// </summary>
/// <param name="Title">The title of the document.</param>
/// <param name="TypeId">Its type.</param>
/// <param name="OrganizationUnitId">The unit it is written in.</param>
/// <param name="Fields">The own fields of the type.</param>
public sealed record AcceptDealRoomOfferRequestDto(
    [Display(Name = "Назва")][Required][MaxLength(Document.TitleMaxLength)] string Title,
    [Display(Name = "Вид документа")][Required] Guid? TypeId,
    [Display(Name = "Підрозділ")][Required] Guid? OrganizationUnitId,
    [Display(Name = "Поля")][MaxLength(DocumentFields.MaxFields)] IReadOnlyList<DocumentFieldInputDto>? Fields = null);
