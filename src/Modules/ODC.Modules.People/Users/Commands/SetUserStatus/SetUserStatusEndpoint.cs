using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.SetUserStatus;

/// <summary>
/// <c>PUT /api/v1/users/{id}/status</c>.
/// </summary>
internal sealed class SetUserStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUsers(api).MapPut("{id:guid}/status", HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Blocks or unblocks the account.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="status">The new state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UserStatusRequestDto status,
        IRequestHandler<SetUserStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetUserStatusCommand(id, status.IsActive!.Value), cancellationToken)).ToNoContent();
}
