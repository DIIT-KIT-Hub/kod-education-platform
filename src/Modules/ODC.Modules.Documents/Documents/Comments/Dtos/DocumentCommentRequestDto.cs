using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Comments.Domain;

namespace ODC.Modules.Documents.Documents.Comments.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/comments</c> and <c>PUT …/comments/{commentId}</c>.
/// </summary>
/// <param name="Body">The plain text.</param>
public sealed record DocumentCommentRequestDto([Display(Name = "Коментар")][Required][MaxLength(DocumentComment.BodyMaxLength)] string Body);
