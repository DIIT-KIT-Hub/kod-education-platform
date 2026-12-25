using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;

/// <summary>
/// Closes a case: it takes no more documents and its retention period is counted from the next year.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record CloseCaseFileCommand(Guid Id) : ICommand<Result>;
