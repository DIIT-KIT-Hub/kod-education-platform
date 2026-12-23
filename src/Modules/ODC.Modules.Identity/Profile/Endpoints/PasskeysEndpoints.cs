using ODC.Modules.Identity.Profile.Commands.AddPasskey;
using ODC.Modules.Identity.Profile.Commands.RemovePasskey;
using ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;
using ODC.Modules.Identity.Profile.Queries.ListPasskeys;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Profile.Endpoints;

/// <summary>
/// The person's own passkeys.
/// </summary>
internal static class PasskeysEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/profile/passkeys</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapPasskeys(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile/passkeys")
            .WithTags("Profile")
            .MapEndpoint<ListPasskeysEndpoint>()
            .MapEndpoint<StartAddingPasskeyEndpoint>()
            .MapEndpoint<AddPasskeyEndpoint>()
            .MapEndpoint<RemovePasskeyEndpoint>();
}
