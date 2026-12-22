using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// The request.
/// </summary>
/// <param name="File">The uploaded file.</param>
/// <param name="DryRun">Whether the file is only validated.</param>
[RequirePermission(Permissions.Users.Import)]
[RequiresStepUp]
public sealed record ImportUsersCommand(FileUpload File, bool DryRun) : ICommand<Result<UserImportReportDto>>;
