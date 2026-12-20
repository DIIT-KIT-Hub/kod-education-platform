using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.People.Roles.Commands.CreateRole;
using ODC.Modules.People.Roles.Commands.DeleteRole;
using ODC.Modules.People.Roles.Commands.UpdateRole;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.GetRole;
using ODC.Modules.People.Roles.Queries.ListRoles;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles.Controllers;

/// <summary>
/// The roles every organization shares, with their permissions.
/// </summary>
[Route("api/v1/roles")]
[RequirePermission(Permissions.Roles.Manage)]
internal sealed class RolesController : ApiControllerBase
{
    /// <summary>
    /// Lists roles.
    /// </summary>
    /// <param name="query">The search, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<Results<Ok<PagedResult<RoleListItemDto>>, ProblemHttpResult>> ListRolesAsync(
        [FromQuery] ListRolesQuery query,
        IRequestHandler<ListRolesQuery, Result<PagedResult<RoleListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Gets a role.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The role.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<RoleDetailsDto>, ProblemHttpResult>> GetRoleAsync(
        Guid id,
        IRequestHandler<GetRoleQuery, Result<RoleDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetRoleQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Creates a custom role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CreateRoleAsync(
        RoleFormDto role,
        IRequestHandler<CreateRoleCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateRoleCommand(role), cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/roles/{id}");

    /// <summary>
    /// Replaces a role's name, description and permissions.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="role">The role.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateRoleAsync(
        Guid id,
        RoleFormDto role,
        IRequestHandler<UpdateRoleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateRoleCommand(id, role), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a custom role that nobody holds.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteRoleAsync(
        Guid id,
        IRequestHandler<DeleteRoleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteRoleCommand(id), cancellationToken)).ToNoContent();
}
