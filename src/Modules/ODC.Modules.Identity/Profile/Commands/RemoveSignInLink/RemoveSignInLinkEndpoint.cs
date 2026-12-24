using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RemoveSignInLink;

/// <summary>
/// <c>DELETE /api/v1/profile/sign-in-links/{provider}</c>.
/// </summary>
internal sealed class RemoveSignInLinkEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{provider}", HandleAsync);

    /// <summary>
    /// Detaches the account from a provider. Needs a fresh confirmation with a second factor (403 <c>step_up_required</c>).
    /// </summary>
    /// <param name="provider">The provider's name in the links.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 404 without such a link.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        string provider,
        IRequestHandler<RemoveSignInLinkCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveSignInLinkCommand(provider), cancellationToken)).ToNoContent();
}
