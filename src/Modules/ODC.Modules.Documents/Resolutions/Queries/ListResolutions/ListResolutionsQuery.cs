using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.ListResolutions;

/// <summary>
/// Paging and filter parameters of a list of resolutions.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListResolutionsQuery : PageRequest, IQuery<Result<PagedResult<ResolutionListItemDto>>>
{
    /// <summary>
    /// Gets whose resolutions are listed (those assigned to the user when not given).
    /// </summary>
    public ResolutionListScope? Scope { get; init; }

    /// <summary>
    /// Gets the state filter.
    /// </summary>
    public ResolutionListState? State { get; init; }
}
