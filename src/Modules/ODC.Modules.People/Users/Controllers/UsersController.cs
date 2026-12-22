using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.People.Contracts.Queries;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Commands.ResetUserAuthenticator;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.RevokeUserSessions;
using ODC.Modules.People.Users.Commands.SendUserInvitation;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Controllers;

/// <summary>
/// The people of the organization: their cards, positions and the security of their accounts.
/// </summary>
[Route("api/v1/users")]
[RequirePermission(Permissions.Users.View)]
internal sealed class UsersController : ApiControllerBase
{
    /// <summary>
    /// Lists user accounts.
    /// </summary>
    /// <param name="filter">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<Results<Ok<PagedResult<UserListItemDto>>, ProblemHttpResult>> ListUsersAsync(
        [FromQuery] UserFilterDto filter,
        IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUsersQuery(filter), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="search">The number with the filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [EnableRateLimiting(RateLimitPolicies.ExpensiveReads)]
    [HttpPost("searches")]
    public async Task<Results<Ok<PagedResult<UserListItemDto>>, ProblemHttpResult>> SearchUsersAsync(
        UserSearchRequestDto search,
        IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUsersQuery(search.ToFilter(), search.TaxNumber ?? string.Empty), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the units of the user filters (organizations the user sees) or of the position editor (organizations the
    /// user manages), in tree order.
    /// </summary>
    /// <param name="units">Lists the units of a permission scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="manage">Whether the units of the position editor are listed.</param>
    /// <returns>The units.</returns>
    [HttpGet("units")]
    public async Task<Ok<IReadOnlyList<UnitOptionDto>>> ListUserUnitsAsync(
        IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> units,
        CancellationToken cancellationToken,
        bool manage = false)
        => TypedResults.Ok(await units.HandleAsync(new ListUnitOptionsQuery(manage ? Permissions.Users.Manage : Permissions.Users.View), cancellationToken));

    /// <summary>
    /// Lists the roles for the filters and the position editor.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    [HttpGet("roles")]
    public async Task<Ok<IReadOnlyList<RoleOptionDto>>> ListUserRolesAsync(
        IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));

    /// <summary>
    /// Gets a user account.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<UserDetailsDto>, ProblemHttpResult>> GetUserAsync(
        Guid id,
        IRequestHandler<GetUserQuery, Result<UserDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUserQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Creates an account without a password; the owner gets the invitation to activate it.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    [RequirePermission(Permissions.Users.Manage)]
    public async Task<Results<Created<UserIdResponseDto>, ProblemHttpResult>> CreateUserAsync(
        UserFormDto user,
        IRequestHandler<CreateUserCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateUserCommand(user), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"{ApiRoutes.Root}/users/{result.Value}", new UserIdResponseDto(result.Value))
            : result.Error.ToProblem();
    }

    /// <summary>
    /// Replaces the account data and positions.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="user">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Users.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateUserAsync(
        Guid id,
        UserFormDto user,
        IRequestHandler<UpdateUserCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUserCommand(id, user), cancellationToken)).ToNoContent();

    /// <summary>
    /// Blocks or unblocks the account.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="status">The new state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/status")]
    [RequirePermission(Permissions.Users.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> SetUserStatusAsync(
        Guid id,
        UserStatusRequestDto status,
        IRequestHandler<SetUserStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetUserStatusCommand(id, status.IsActive!.Value), cancellationToken)).ToNoContent();

    /// <summary>
    /// Sends the invitation to activate the account again.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/invitations")]
    [RequirePermission(Permissions.Users.Security)]
    public async Task<Results<NoContent, ProblemHttpResult>> SendUserInvitationAsync(
        Guid id,
        IRequestHandler<SendUserInvitationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SendUserInvitationCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Resets the password: it is removed, every sign-in ends and the owner chooses a new one through the activation.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/password-resets")]
    [RequirePermission(Permissions.Users.Security)]
    public async Task<Results<NoContent, ProblemHttpResult>> ResetUserPasswordAsync(
        Guid id,
        IRequestHandler<ResetUserPasswordCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResetUserPasswordCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Removes the enrolled authenticator; the user enrolls a new one at the next sign-in.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}/authenticator")]
    [RequirePermission(Permissions.Users.Security)]
    public async Task<Results<NoContent, ProblemHttpResult>> ResetUserAuthenticatorAsync(
        Guid id,
        IRequestHandler<ResetUserAuthenticatorCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResetUserAuthenticatorCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Ends all sessions of the user.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}/sessions")]
    [RequirePermission(Permissions.Users.Security)]
    public async Task<Results<NoContent, ProblemHttpResult>> RevokeUserSessionsAsync(
        Guid id,
        IRequestHandler<RevokeUserSessionsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeUserSessionsCommand(id), cancellationToken)).ToNoContent();
}
