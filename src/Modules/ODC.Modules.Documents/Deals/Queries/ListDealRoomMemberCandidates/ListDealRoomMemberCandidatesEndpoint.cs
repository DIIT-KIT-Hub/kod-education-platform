using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMemberCandidates;

/// <summary>
/// <c>GET /api/v1/deal-rooms/{id}/member-candidates</c>.
/// </summary>
internal sealed class ListDealRoomMemberCandidatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/member-candidates", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds people a lead may let into the room (at most 10): those of the organization by a part of a name or an e-mail,
    /// a person of another organization by the whole e-mail address.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <param name="role">The role they would have (a member unless said otherwise).</param>
    /// <returns>The people.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UserLookupItemDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListDealRoomMemberCandidatesQuery, Result<IReadOnlyList<UserLookupItemDto>>> handler,
        CancellationToken cancellationToken,
        string? term = null,
        DealRoomRole? role = null)
        => (await handler.HandleAsync(new ListDealRoomMemberCandidatesQuery(id, term ?? string.Empty, role ?? DealRoomRole.Member), cancellationToken)).ToOk();
}
