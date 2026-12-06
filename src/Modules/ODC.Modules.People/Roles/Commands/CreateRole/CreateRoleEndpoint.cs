using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.CreateRole;

/// <summary>
/// <c>POST /api/v1/roles</c>.
/// </summary>
internal sealed class CreateRoleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Creates a custom role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        RoleFormDto role,
        IRequestHandler<CreateRoleCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateRoleCommand(role), cancellationToken)).ToCreated(static id => $"{ApiEndpoints.Base}/roles/{id}");
}
