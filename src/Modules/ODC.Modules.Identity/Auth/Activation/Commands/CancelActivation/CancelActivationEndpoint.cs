using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Activation.Commands.CancelActivation;

/// <summary>
/// <c>DELETE /api/v1/auth/activation</c>.
/// </summary>
internal sealed class CancelActivationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete(string.Empty, Handle);

    /// <summary>
    /// Forgets the activation of this browser (to start over with another e-mail).
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>204.</returns>
    private static NoContent Handle(HttpResponse response)
    {
        ActivationCookie.Delete(response);
        return TypedResults.NoContent();
    }
}
