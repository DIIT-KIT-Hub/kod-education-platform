using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.CancelResolution;

/// <summary>
/// Calls a resolution off: who wrote it or one above it, or whoever manages the document.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="Reason">Why, if that is said.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record CancelResolutionCommand(Guid Id, string? Reason, int Revision) : ICommand<Result>;
