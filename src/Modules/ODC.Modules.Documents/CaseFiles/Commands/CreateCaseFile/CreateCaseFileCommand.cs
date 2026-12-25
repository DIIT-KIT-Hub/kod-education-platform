using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;

/// <summary>
/// Adds a case to the nomenclature of a year.
/// </summary>
/// <param name="Year">The year.</param>
/// <param name="Details">The line of the nomenclature.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record CreateCaseFileCommand(int Year, CaseFileDetails Details) : ICommand<Result<Guid>>;
