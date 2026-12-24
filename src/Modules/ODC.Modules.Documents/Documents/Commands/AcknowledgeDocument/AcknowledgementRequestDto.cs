using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/acknowledgement</c>.
/// </summary>
/// <param name="SubmittedAt">When the document the person was shown had been sent (<c>submittedAt</c> of its card).</param>
public sealed record AcknowledgementRequestDto(
    [Display(Name = "Час надсилання документа")][Required] DateTimeOffset? SubmittedAt);
