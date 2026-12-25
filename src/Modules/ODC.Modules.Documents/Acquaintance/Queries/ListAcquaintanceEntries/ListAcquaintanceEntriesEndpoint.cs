using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;

/// <summary>
/// <c>GET /api/v1/documents/{id}/acquaintance/rounds/{roundId}/entries</c>.
/// </summary>
internal sealed class ListAcquaintanceEntriesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/acquaintance/rounds/{roundId:guid}/entries", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Lists the people of a round by their names (100 a page).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="unitId">Only people of this unit.</param>
    /// <param name="state">Only people in this state.</param>
    /// <param name="page">The page (from 1).</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<AcquaintanceEntryDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        IRequestHandler<ListAcquaintanceEntriesQuery, Result<PagedResult<AcquaintanceEntryDto>>> handler,
        CancellationToken cancellationToken,
        Guid? unitId = null,
        AcquaintanceEntryState? state = null,
        int page = 1)
        => (await handler.HandleAsync(new ListAcquaintanceEntriesQuery(id, roundId, unitId, state, page), cancellationToken)).ToOk();
}
