using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.UpdateUser;

/// <summary>
/// <c>PUT /api/v1/users/{id}</c>.
/// </summary>
internal sealed class UpdateUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUsers(api).MapPut("{id:guid}", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Replaces the account data and positions.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="user">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UserFormDto user,
        IRequestHandler<UpdateUserCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUserCommand(id, user), cancellationToken)).ToNoContent();
}
