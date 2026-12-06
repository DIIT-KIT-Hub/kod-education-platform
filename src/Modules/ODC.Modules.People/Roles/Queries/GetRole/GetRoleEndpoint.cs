using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Queries.GetRole;

/// <summary>
/// <c>GET /api/v1/roles/{id}</c>.
/// </summary>
internal sealed class GetRoleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a role.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The role.</returns>
    private static async Task<Results<Ok<RoleDetailsDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetRoleQuery, Result<RoleDetailsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetRoleQuery(id), cancellationToken)).ToOk();
}
