using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;

/// <summary>
/// <c>PUT /api/v1/signer-groups/{id}</c>.
/// </summary>
internal sealed class UpdateSignerGroupEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageRoutes)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.SignerGroups);

    /// <summary>
    /// Changes the name and the people of a group. A document whose route reached the group already keeps the people it
    /// found (409 <c>concurrency</c> for another revision).
    /// </summary>
    /// <param name="id">The group.</param>
    /// <param name="body">The group as it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateSignerGroupRequestDto body,
        IRequestHandler<UpdateSignerGroupCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateSignerGroupCommand(id, body.Name, body.MemberIds, body.Revision), cancellationToken)).ToNoContent();
}
