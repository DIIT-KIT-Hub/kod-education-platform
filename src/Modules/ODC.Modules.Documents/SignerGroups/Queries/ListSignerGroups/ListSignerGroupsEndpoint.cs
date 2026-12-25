using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;

/// <summary>
/// <c>GET /api/v1/signer-groups</c>.
/// </summary>
internal sealed class ListSignerGroupsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageRoutes);

    /// <summary>
    /// Lists the groups of signers with their people.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups in the order of names.</returns>
    private static async Task<Ok<IReadOnlyList<SignerGroupDto>>> HandleAsync(
        IRequestHandler<ListSignerGroupsQuery, IReadOnlyList<SignerGroupDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSignerGroupsQuery(), cancellationToken));
}
