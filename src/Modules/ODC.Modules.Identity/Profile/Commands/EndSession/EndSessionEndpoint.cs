using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.EndSession;

/// <summary>
/// <c>DELETE /api/v1/profile/sessions/{id}</c>.
/// </summary>
internal sealed class EndSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Ends another sign-in of the account: that browser has to sign in again. Needs a fresh confirmation with a second
    /// factor (403 <c>step_up_required</c>); the sign-in of the request itself is refused (400 <c>current_session</c>).
    /// </summary>
    /// <param name="id">The sign-in.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ClaimsPrincipal principal,
        IRequestHandler<EndSessionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndSessionCommand(id, principal.SignInId ?? Guid.Empty), cancellationToken)).ToNoContent();
}
