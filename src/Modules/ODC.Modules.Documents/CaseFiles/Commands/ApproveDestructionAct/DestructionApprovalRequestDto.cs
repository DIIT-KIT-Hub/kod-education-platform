using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;

/// <summary>
/// Body of <c>POST /api/v1/destruction-acts/{id}/approvals</c>.
/// </summary>
/// <param name="As">The capacity the user approves in.</param>
public sealed record DestructionApprovalRequestDto([Display(Name = "Хто погоджує")][Required] DestructionApprover? As);
