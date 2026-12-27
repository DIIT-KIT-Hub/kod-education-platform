using ODC.Modules.Identity.Auth.Commands.ConfirmStepUp;
using ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;
using ODC.Modules.Identity.Auth.Commands.StartPasskeyStepUp;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Endpoints;

/// <summary>
/// The fresh confirmation with a second factor that a sensitive action needs (403 <c>step_up_required</c>, audit AUTH-01):
/// it holds for ten minutes in this very sign-in.
/// </summary>
internal static class StepUpEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/auth/step-up</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapStepUp(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/auth/step-up")
            .WithTags("Auth")
            .WorksDuringMaintenance("ending or changing the maintenance needs a fresh confirmation")
            .MapEndpoint<ConfirmStepUpEndpoint>()
            .MapEndpoint<StartPasskeyStepUpEndpoint>()
            .MapEndpoint<ConfirmStepUpWithPasskeyEndpoint>();
}
