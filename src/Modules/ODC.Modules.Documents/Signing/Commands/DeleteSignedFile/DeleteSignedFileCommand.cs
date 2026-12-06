using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;

/// <summary>
/// Deletes one of the current user's signed files with every file it keeps (frees the quota).
/// </summary>
/// <param name="Id">The signed file.</param>
[RequirePermission(Permissions.Signing.Use)]
public sealed record DeleteSignedFileCommand(Guid Id) : ICommand<Result>;
