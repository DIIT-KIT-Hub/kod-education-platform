using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;

/// <summary>
/// Body of <c>POST /api/v1/deal-rooms/{id}/documents</c>.
/// </summary>
/// <param name="DocumentId">The main document; its annexes come with it.</param>
/// <param name="ShowsDraft">Whether the members see it while it is a draft nobody sent (none: they do not).</param>
public sealed record AddDealRoomDocumentRequestDto([Display(Name = "Документ")][Required] Guid? DocumentId, bool? ShowsDraft = null);
