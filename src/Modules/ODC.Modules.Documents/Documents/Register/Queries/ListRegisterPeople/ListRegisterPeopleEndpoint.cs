using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterPeople;

/// <summary>
/// <c>GET /api/v1/documents/filter-people</c>.
/// </summary>
internal sealed class ListRegisterPeopleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("filter-people", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds the authors and participants of the documents visible to the current user, to filter the register by.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name (at least two letters).</param>
    /// <param name="personId">The person a saved address of the register names.</param>
    /// <returns>The people (at most ten).</returns>
    private static async Task<Ok<IReadOnlyList<DocumentPersonDto>>> HandleAsync(
        IRequestHandler<ListRegisterPeopleQuery, IReadOnlyList<DocumentPersonDto>> handler,
        CancellationToken cancellationToken,
        string? term = null,
        Guid? personId = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListRegisterPeopleQuery(term, personId), cancellationToken));
}
