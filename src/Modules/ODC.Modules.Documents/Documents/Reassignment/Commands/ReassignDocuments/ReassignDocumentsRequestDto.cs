using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// Body of <c>POST /api/v1/document-reassignments</c>.
/// </summary>
/// <param name="FromId">Who is replaced.</param>
/// <param name="ToId">Who is asked instead.</param>
public sealed record ReassignDocumentsRequestDto(
    [Display(Name = "Кого замінити")][Required] Guid? FromId,
    [Display(Name = "Ким замінити")][Required] Guid? ToId);
