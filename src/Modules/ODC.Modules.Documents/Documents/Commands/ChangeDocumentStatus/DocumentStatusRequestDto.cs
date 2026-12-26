using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Dtos;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/status</c>: the target life-cycle state.
/// Allowed transitions: Draft/Rejected → InSigning (submit), InSigning → Draft (withdraw), Signed/Rejected → Archived.
/// </summary>
/// <param name="Status">The target state.</param>
/// <param name="Revision">The revision of the document as its card tells it: a sending needs it, the other changes do not.</param>
/// <param name="AnnexRevisions">The annexes with their revisions, in the order the card tells them: a sending of a document with
/// annexes needs them.</param>
public sealed record DocumentStatusRequestDto(
    [Display(Name = "Статус")][Required] DocumentStatus? Status,
    [Display(Name = "Версія документа")] int? Revision = null,
    [Display(Name = "Версії додатків")][MaxLength(Document.MaxAnnexes)] IReadOnlyList<AnnexRevisionInputDto>? AnnexRevisions = null);
