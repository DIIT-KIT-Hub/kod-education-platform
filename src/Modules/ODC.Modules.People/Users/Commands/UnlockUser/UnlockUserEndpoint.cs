using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.UnlockUser;

/// <summary>
/// <c>DELETE /api/v1/users/{id}/lockout</c>.
/// </summary>
internal sealed class UnlockUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/lockout", HandleAsync)
            .RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Lifts the locks of the user's sign-in.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<UnlockUserCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UnlockUserCommand(id), cancellationToken)).ToNoContent();
}
