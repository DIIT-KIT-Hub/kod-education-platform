using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Commands.RejectDocument;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/rejections</c>.
/// </summary>
/// <param name="Reason">The reason of the rejection.</param>
public sealed record RejectionRequestDto([Display(Name = "Причина відмови")][Required][MaxLength(DocumentSigner.CommentMaxLength)] string Reason);
