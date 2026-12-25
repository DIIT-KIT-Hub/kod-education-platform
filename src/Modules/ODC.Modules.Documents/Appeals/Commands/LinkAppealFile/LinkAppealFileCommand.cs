using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;

/// <summary>
/// Adds a registered incoming document to an appeal, which opens it to the executor.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record LinkAppealFileCommand(Guid Id, Guid DocumentId, int Revision) : ICommand<Result>;
