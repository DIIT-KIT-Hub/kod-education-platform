using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserAuthenticator;

/// <summary>
/// <c>DELETE /api/v1/users/{id}/authenticator</c>.
/// </summary>
internal sealed class ResetUserAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => UserDirectory.MapUsers(api).MapDelete("{id:guid}/authenticator", HandleAsync).RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Removes the enrolled authenticator; the user enrolls a new one at the next sign-in.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ResetUserAuthenticatorCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResetUserAuthenticatorCommand(id), cancellationToken)).ToNoContent();
}
