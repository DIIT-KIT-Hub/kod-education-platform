using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;

/// <summary>
/// Begins the execution of an approved act: the documents of its cases are destroyed for good.
/// </summary>
/// <param name="Id">The act.</param>
/// <param name="Number">The number of the act typed by the user.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
[RequiresStepUp]
public sealed record ExecuteDestructionActCommand(Guid Id, string Number) : ICommand<Result>;
