using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.RevokeUserSessions;

/// <summary>
/// <c>DELETE /api/v1/users/{id}/sessions</c>.
/// </summary>
internal sealed class RevokeUserSessionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => UserDirectory.MapUsers(api).MapDelete("{id:guid}/sessions", HandleAsync).RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Ends all sessions of the user.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<RevokeUserSessionsCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeUserSessionsCommand(id), cancellationToken)).ToNoContent();
}
