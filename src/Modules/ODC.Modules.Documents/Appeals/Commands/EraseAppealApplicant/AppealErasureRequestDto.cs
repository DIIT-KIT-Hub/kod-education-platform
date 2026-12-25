using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// Body of <c>POST /api/v1/appeals/{id}/erasure</c>.
/// </summary>
/// <param name="Revision">The revision of the appeal that was shown.</param>
public sealed record AppealErasureRequestDto([Display(Name = "Версія звернення")][Required] int? Revision);
