using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// Takes a resolution under control or off it: who wrote it or one above it, or whoever manages the document.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="IsControlled">Whether its execution is watched from now on.</param>
/// <param name="Revision">The revision that was shown.</param>
/// <param name="Reason">Why; taking it off must say it.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ChangeControlCommand(Guid Id, bool IsControlled, int Revision, string? Reason = null) : ICommand<Result>;
