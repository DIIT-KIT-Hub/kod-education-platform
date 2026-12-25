using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;

/// <summary>
/// Copies the open cases of a year, without their documents, to the next one.
/// </summary>
/// <param name="FromYear">The year to copy.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record RollOverCaseFilesCommand(int FromYear) : ICommand<Result<RollOverResultDto>>;
