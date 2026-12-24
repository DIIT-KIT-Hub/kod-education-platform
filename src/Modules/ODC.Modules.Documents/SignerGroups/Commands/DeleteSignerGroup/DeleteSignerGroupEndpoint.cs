using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.DeleteSignerGroup;

/// <summary>
/// <c>DELETE /api/v1/signer-groups/{id}</c>.
/// </summary>
internal sealed class DeleteSignerGroupEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageRoutes)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.SignerGroups);

    /// <summary>
    /// Deletes a group (409 <c>signer_group_in_use</c> while a route still has to reach it or a saved route names it).
    /// </summary>
    /// <param name="id">The group.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteSignerGroupCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteSignerGroupCommand(id), cancellationToken)).ToNoContent();
}
