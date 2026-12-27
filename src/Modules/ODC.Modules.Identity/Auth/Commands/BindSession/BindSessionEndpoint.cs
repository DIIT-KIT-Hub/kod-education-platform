using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.BindSession;

/// <summary>
/// <c>POST /api/v1/auth/session/binding</c>.
/// </summary>
internal sealed class BindSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("session/binding", HandleAsync)
            .WithMetadata(new WithoutAntiforgeryAttribute("The proof is a signature over a challenge issued to this very sign-in, and no other site sends its cookies."))
            .WorksDuringMaintenance("the browser binds a new sign-in to its device by itself");

    /// <summary>
    /// Binds the sign-in to a key of the browser's device. The browser itself sends it, right after a sign-in that offered
    /// the binding; the client's code never does.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="request">The request, whose header carries the proof.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session instructions.</returns>
    private static async Task<Results<Ok<SessionInstructionsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<BindSessionCommand, Result<SessionInstructionsDto>> handler,
        ClaimsPrincipal principal,
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var command = new BindSessionCommand(principal.SignInId ?? Guid.Empty, DeviceHeaders.ReadString(request.Headers[DeviceHeaders.Response]));
        return (await handler.HandleAsync(command, cancellationToken)).ToOk();
    }
}
