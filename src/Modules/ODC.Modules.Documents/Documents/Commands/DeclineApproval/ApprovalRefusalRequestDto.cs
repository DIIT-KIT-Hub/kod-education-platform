using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Commands.DeclineApproval;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/approval-refusal</c>.
/// </summary>
/// <param name="SubmittedAt">When the document the person was shown had been sent (<c>submittedAt</c> of its card).</param>
/// <param name="Reason">The reason of the refusal.</param>
public sealed record ApprovalRefusalRequestDto(
    [Display(Name = "Час надсилання документа")][Required] DateTimeOffset? SubmittedAt,
    [Display(Name = "Причина відмови")][Required][MaxLength(DocumentSigner.CommentMaxLength)] string Reason);
