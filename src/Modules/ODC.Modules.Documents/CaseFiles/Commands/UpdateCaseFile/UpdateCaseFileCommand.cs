using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;

/// <summary>
/// Changes an open case of the nomenclature; its year stays.
/// </summary>
/// <param name="Id">The case.</param>
/// <param name="Details">The line of the nomenclature.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record UpdateCaseFileCommand(Guid Id, CaseFileDetails Details, string? Revision = null) : ICommand<Result>;
