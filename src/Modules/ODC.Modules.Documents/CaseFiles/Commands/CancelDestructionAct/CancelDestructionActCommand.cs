using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.CancelDestructionAct;

/// <summary>
/// Cancels an act of destruction nobody began to carry out.
/// </summary>
/// <param name="Id">The act.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record CancelDestructionActCommand(Guid Id) : ICommand<Result>;
