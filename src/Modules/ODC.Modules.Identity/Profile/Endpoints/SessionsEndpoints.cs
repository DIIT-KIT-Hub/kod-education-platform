using ODC.Modules.Identity.Profile.Commands.EndSession;
using ODC.Modules.Identity.Profile.Queries.ListSessions;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Profile.Endpoints;

/// <summary>
/// The person's own active sign-ins.
/// </summary>
internal static class SessionsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/profile/sessions</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSessions(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/profile/sessions")
            .WithTags("Profile")
            .MapEndpoint<ListSessionsEndpoint>()
            .MapEndpoint<EndSessionEndpoint>();
}
