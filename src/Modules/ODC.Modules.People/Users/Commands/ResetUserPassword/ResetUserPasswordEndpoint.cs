using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserPassword;

/// <summary>
/// <c>POST /api/v1/users/{id}/password-resets</c>.
/// </summary>
internal sealed class ResetUserPasswordEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => UserDirectory.MapUsers(api).MapPost("{id:guid}/password-resets", HandleAsync).RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Resets the password: it is removed, every sign-in ends and the owner chooses a new one through the activation.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<ResetUserPasswordCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResetUserPasswordCommand(id), cancellationToken)).ToNoContent();
}
