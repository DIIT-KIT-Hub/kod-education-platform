using ODC.Modules.Identity.Auth.Activation.Commands.CancelActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Activation.Queries.GetActivationStatus;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Activation.Endpoints;

/// <summary>
/// The activation of an account by a one-time code sent by e-mail: the request, the code, the password. An encrypted
/// cookie binds an activation to one browser (<see cref="ActivationCookie"/>); the rules themselves are in
/// <see cref="AccountActivationService"/>.
/// </summary>
internal static class AccountActivationEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/auth/activation</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAccountActivation(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/auth/activation")
            .WithTags("AccountActivation")
            .AllowAnonymous()
            .MapEndpoint<GetActivationStatusEndpoint>()
            .MapEndpoint<StartActivationEndpoint>()
            .MapEndpoint<CancelActivationEndpoint>()
            .MapEndpoint<VerifyActivationCodeEndpoint>()
            .MapEndpoint<SetActivationPasswordEndpoint>();
}
