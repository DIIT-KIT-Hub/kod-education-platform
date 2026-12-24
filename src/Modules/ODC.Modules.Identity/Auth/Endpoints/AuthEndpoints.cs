using ODC.Modules.Identity.Auth.Commands.BindSession;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.CompleteSignIn;
using ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;
using ODC.Modules.Identity.Auth.Commands.RenewSession;
using ODC.Modules.Identity.Auth.Commands.ReportActivity;
using ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.SetLanguage;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;
using ODC.Modules.Identity.Auth.Commands.SignOut;
using ODC.Modules.Identity.Auth.Commands.StartPasskeySignIn;
using ODC.Modules.Identity.Auth.Queries.GetAuthContext;
using ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;
using ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;
using ODC.Modules.Identity.Auth.Queries.GetSession;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Endpoints;

/// <summary>
/// The sign-in with its second factor, the session, the password and the language.
/// </summary>
internal static class AuthEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/auth</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAuth(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/auth")
            .WithTags("Auth")
            .MapEndpoint<GetAuthContextEndpoint>()
            .MapEndpoint<SignInEndpoint>()
            .MapEndpoint<StartPasskeySignInEndpoint>()
            .MapEndpoint<SignInWithPasskeyEndpoint>()
            .MapEndpoint<GetPendingSignInEndpoint>()
            .MapEndpoint<CompleteSignInWithAuthenticatorEndpoint>()
            .MapEndpoint<CompleteSignInWithRecoveryCodeEndpoint>()
            .MapEndpoint<GetAuthenticatorKeyEndpoint>()
            .MapEndpoint<SendAuthenticatorCodeEndpoint>()
            .MapEndpoint<ConfirmAuthenticatorCodeEndpoint>()
            .MapEndpoint<EnrollAuthenticatorEndpoint>()
            .MapEndpoint<GetSessionEndpoint>()
            .MapEndpoint<ReportActivityEndpoint>()
            .MapEndpoint<BindSessionEndpoint>()
            .MapEndpoint<RenewSessionEndpoint>()
            .MapEndpoint<SignOutEndpoint>()
            .MapEndpoint<ChangePasswordEndpoint>()
            .MapEndpoint<SetLanguageEndpoint>();
}
