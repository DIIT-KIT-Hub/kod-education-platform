using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalEntries;

/// <summary>
/// <c>GET /api/v1/registration-journals/{id}/entries</c>.
/// </summary>
internal sealed class ListJournalEntriesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/entries", HandleAsync)
            .RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage);

    /// <summary>
    /// Lists the lines of a journal by their indexes; of a document the user does not see only the index and the day.
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="filter">The page and the filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<JournalEntryDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [AsParameters] JournalFilterDto filter,
        IRequestHandler<ListJournalEntriesQuery, Result<PagedResult<JournalEntryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListJournalEntriesQuery(id, filter), cancellationToken)).ToOk();
}
