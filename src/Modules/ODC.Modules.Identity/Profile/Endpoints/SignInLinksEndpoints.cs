using ODC.Modules.Identity.Profile.Commands.RemoveSignInLink;
using ODC.Modules.Identity.Profile.Queries.ListSignInLinks;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Profile.Endpoints;

/// <summary>
/// The providers the person signs in with.
/// </summary>
internal static class SignInLinksEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/profile/sign-in-links</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSignInLinks(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile/sign-in-links")
            .WithTags("Profile")
            .MapEndpoint<ListSignInLinksEndpoint>()
            .MapEndpoint<RemoveSignInLinkEndpoint>();
}
