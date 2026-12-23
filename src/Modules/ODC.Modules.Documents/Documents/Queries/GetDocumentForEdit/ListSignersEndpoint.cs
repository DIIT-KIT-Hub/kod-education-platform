using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// <c>GET /api/v1/documents/signers</c>.
/// </summary>
internal sealed class ListSignersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("signers", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds active users to add to a signing route.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> HandleAsync(
        IRequestHandler<ListSignerOptionsQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListSignerOptionsQuery(term ?? string.Empty), cancellationToken));
}
