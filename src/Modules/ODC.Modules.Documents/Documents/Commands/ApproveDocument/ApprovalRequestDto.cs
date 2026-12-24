using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Commands.ApproveDocument;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/approval</c>.
/// </summary>
/// <param name="SubmittedAt">When the document the person was shown had been sent (<c>submittedAt</c> of its card).</param>
/// <param name="Comment">What the approver adds.</param>
public sealed record ApprovalRequestDto(
    [Display(Name = "Час надсилання документа")][Required] DateTimeOffset? SubmittedAt,
    [Display(Name = "Коментар")][MaxLength(DocumentSigner.CommentMaxLength)] string? Comment);
