using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;

/// <summary>
/// <c>GET /api/v1/resolutions/control/removals</c>.
/// </summary>
internal sealed class ListControlRemovalsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("control/removals", HandleAsync)
            .RequirePermission(Permissions.Documents.Control, Permissions.Documents.Manage);

    /// <summary>
    /// Lists what was taken off control in the units the user watches: who did it, when and why.
    /// </summary>
    /// <param name="query">The paging and the period.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, the latest first.</returns>
    private static async Task<Results<Ok<PagedResult<ControlRemovalDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListControlRemovalsQuery query,
        IRequestHandler<ListControlRemovalsQuery, Result<PagedResult<ControlRemovalDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
