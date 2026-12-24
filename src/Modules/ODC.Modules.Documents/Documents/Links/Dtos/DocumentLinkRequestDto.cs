using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Links.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/links</c>.
/// </summary>
/// <param name="DocumentId">The other document.</param>
/// <param name="Kind">What the document is to the other one.</param>
public sealed record DocumentLinkRequestDto(
    [Display(Name = "Документ")][Required] Guid DocumentId,
    [Display(Name = "Вид зв'язку")][Required] DocumentLinkKind? Kind);
