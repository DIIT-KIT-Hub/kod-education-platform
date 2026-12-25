using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;

/// <summary>
/// Body of <c>POST /api/v1/destruction-acts/{id}/execution</c>.
/// </summary>
/// <param name="Number">The number of the act as the user typed it.</param>
public sealed record DestructionExecutionRequestDto([Display(Name = "Номер акта")][Required][MaxLength(DestructionAct.NameMaxLength)] string Number);
