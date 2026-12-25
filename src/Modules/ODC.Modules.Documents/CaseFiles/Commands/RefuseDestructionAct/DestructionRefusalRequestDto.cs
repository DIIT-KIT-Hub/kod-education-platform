using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;

/// <summary>
/// Body of <c>POST /api/v1/destruction-acts/{id}/refusal</c>.
/// </summary>
/// <param name="Reason">The reason.</param>
public sealed record DestructionRefusalRequestDto([Display(Name = "Причина")][Required][MaxLength(DestructionAct.NoteMaxLength)] string Reason);
