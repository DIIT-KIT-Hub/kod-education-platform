using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;

/// <summary>
/// Approves an act of destruction in one of the two capacities.
/// </summary>
/// <param name="Id">The act.</param>
/// <param name="As">The capacity.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
[RequiresStepUp]
public sealed record ApproveDestructionActCommand(Guid Id, DestructionApprover As) : ICommand<Result>;
