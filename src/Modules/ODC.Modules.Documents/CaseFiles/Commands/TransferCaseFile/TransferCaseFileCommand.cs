using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;

/// <summary>
/// Marks a closed case as handed over to the archive.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record TransferCaseFileCommand(Guid Id) : ICommand<Result>;
