using ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;
using ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Profile.Endpoints;

/// <summary>
/// The person's own authenticator: moving the second factor to a new telephone without an administrator (audit AUTH-01).
/// </summary>
internal static class AuthenticatorEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/profile/authenticator</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAuthenticator(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile/authenticator")
            .WithTags("Profile")
            .MapEndpoint<StartReplacingAuthenticatorEndpoint>()
            .MapEndpoint<ReplaceAuthenticatorEndpoint>();
}
