using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Commands.FileDocument;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/case-file</c>.
/// </summary>
/// <param name="CaseFileId">The case.</param>
public sealed record FileDocumentRequestDto([Display(Name = "Справа")][Required] Guid? CaseFileId);
