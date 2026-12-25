using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;

/// <summary>
/// Refuses an act of destruction; its cases may be put into another one.
/// </summary>
/// <param name="Id">The act.</param>
/// <param name="Reason">The reason.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record RefuseDestructionActCommand(Guid Id, string Reason) : ICommand<Result>;
