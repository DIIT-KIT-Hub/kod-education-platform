using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Acquaintance.Queries.SearchAcquaintanceRecipients;

/// <summary>
/// <c>GET /api/v1/acquaintance-recipients</c>.
/// </summary>
internal sealed class SearchAcquaintanceRecipientsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds units, positions, groups of signers and people of the organization by a part of their names.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of a name, two letters at least.</param>
    /// <returns>At most ten of each kind.</returns>
    private static async Task<Ok<IReadOnlyList<RecipientOptionDto>>> HandleAsync(
        IRequestHandler<SearchAcquaintanceRecipientsQuery, IReadOnlyList<RecipientOptionDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchAcquaintanceRecipientsQuery(term), cancellationToken));
}
