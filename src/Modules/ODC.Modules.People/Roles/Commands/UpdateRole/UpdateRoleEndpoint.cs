using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.UpdateRole;

/// <summary>
/// <c>PUT /api/v1/roles/{id}</c>.
/// </summary>
internal sealed class UpdateRoleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapPut("{id:guid}", HandleAsync);

    /// <summary>
    /// Replaces a role's name, description and permissions.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="role">The role.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        RoleFormDto role,
        IRequestHandler<UpdateRoleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateRoleCommand(id, role), cancellationToken)).ToNoContent();
}
