using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.RenewSession;

/// <summary>
/// <c>POST /api/v1/auth/session/renewal</c>.
/// </summary>
internal sealed class RenewSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("session/renewal", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(
                new WithoutSignInAttribute(),
                new WithoutAntiforgeryAttribute("The proof is a signature over a challenge issued to this very sign-in, and scripts cannot set the header that names it."))
            .WorksDuringMaintenance("the browser renews a sign-in bound to its device by itself: a maintenance ends nobody's sign-in");

    /// <summary>
    /// Renews a sign-in bound to a device: the browser itself sends it when the access cookie is over; the client's code never
    /// does. Without a proof in force the answer is 403 with a challenge to sign.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="context">The request, whose headers name the sign-in and carry the proof.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing but the cookies and the next challenge.</returns>
    private static async Task<Results<Ok, StatusCodeHttpResult, ProblemHttpResult>> HandleAsync(
        IRequestHandler<RenewSessionCommand, Result<RenewalAnswer>> handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var headers = context.Request.Headers;
        var proof = headers[DeviceHeaders.Response];
        var command = new RenewSessionCommand(DeviceHeaders.ReadString(headers[DeviceHeaders.SessionId]), proof.Count > 0, DeviceHeaders.ReadString(proof));
        var result = await handler.HandleAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        DeviceHeaders.WriteChallenge(context.Response, result.Value.Challenge, result.Value.SignInId);
        if (result.Value.IsRenewed)
        {
            return TypedResults.Ok();
        }

        return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
    }
}
