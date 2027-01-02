using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;

/// <summary>
/// Body of <c>PUT /api/v1/deal-rooms/{id}/documents/{documentId}</c>; what is left out stays as it is.
/// </summary>
/// <param name="ShowsDraft">Whether the members see the document while it is a draft nobody sent.</param>
/// <param name="Position">Its place in the room, from 1; the others make room.</param>
public sealed record UpdateDealRoomDocumentRequestDto(
    bool? ShowsDraft = null,
    [Display(Name = "Місце документа")][Range(1, DealRoomDocument.MaxPerRoom)] int? Position = null);
