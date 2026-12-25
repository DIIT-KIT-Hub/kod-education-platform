using ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;

/// <summary>
/// Paging and the period of the resolutions taken off control in the units the user watches.
/// </summary>
[RequirePermission(Permissions.Documents.Control, Permissions.Documents.Manage)]
public sealed record ListControlRemovalsQuery : PageRequest, IQuery<Result<PagedResult<ControlRemovalDto>>>
{
    /// <summary>
    /// Gets the period: 30 (when not given), 90 or 365 days, like that of <see cref="GetControlBoardQuery"/>.
    /// </summary>
    public int? Days { get; init; }
}
