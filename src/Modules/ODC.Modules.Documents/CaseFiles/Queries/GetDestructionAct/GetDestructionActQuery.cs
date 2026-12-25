using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;

/// <summary>
/// An act of destruction with its cases.
/// </summary>
/// <param name="Id">The act.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record GetDestructionActQuery(Guid Id) : IQuery<Result<DestructionActDto>>;
