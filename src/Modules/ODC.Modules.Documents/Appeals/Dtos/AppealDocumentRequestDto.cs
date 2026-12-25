using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Body of the requests that name a document of an appeal: its answer or a received one.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealDocumentRequestDto(
    [Display(Name = "Документ")][Required] Guid? DocumentId,
    [Display(Name = "Версія звернення")][Required] int? Revision);
