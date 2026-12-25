using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealFile;

/// <summary>
/// Takes a received document off an appeal; the document stays registered.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record UnlinkAppealFileCommand(Guid Id, Guid DocumentId, int Revision) : ICommand<Result>;
