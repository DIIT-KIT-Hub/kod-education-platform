using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;

/// <summary>
/// Prepares an act of destruction of cases whose retention period is over.
/// </summary>
/// <param name="CaseFileIds">The cases.</param>
/// <param name="Note">A note.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record PrepareDestructionActCommand(IReadOnlyList<Guid> CaseFileIds, string? Note) : ICommand<Result<Guid>>;
