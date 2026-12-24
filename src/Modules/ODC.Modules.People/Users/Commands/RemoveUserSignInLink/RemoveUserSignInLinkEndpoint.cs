using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.RemoveUserSignInLink;

/// <summary>
/// <c>DELETE /api/v1/users/{id}/sign-in-links/{provider}</c>.
/// </summary>
internal sealed class RemoveUserSignInLinkEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/sign-in-links/{provider}", HandleAsync)
            .RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Detaches the user's account from a provider (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="provider">The provider's name in the links.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404 without such a link.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        string provider,
        IRequestHandler<RemoveUserSignInLinkCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveUserSignInLinkCommand(id, provider), cancellationToken)).ToNoContent();
}
