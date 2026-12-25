using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;

/// <summary>
/// Body of <c>POST /api/v1/destruction-acts</c>.
/// </summary>
/// <param name="CaseFileIds">The cases.</param>
/// <param name="Note">A note for the approvers.</param>
public sealed record DestructionActRequestDto(
    [Display(Name = "Справи")][Required][MinLength(1)][MaxLength(DestructionAct.MaxCases)] IReadOnlyList<Guid> CaseFileIds,
    [Display(Name = "Примітки")][MaxLength(DestructionAct.NoteMaxLength)] string? Note = null);
