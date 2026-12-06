using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// Creates the key once (later requests show the same one).
/// </summary>
/// <param name="flow">The shared sign-in steps.</param>
internal sealed class GetAuthenticatorKeyHandler(SignInFlow flow) : IRequestHandler<GetAuthenticatorKeyQuery, Result<AuthenticatorSetupResponse>>
{
    /// <inheritdoc />
    public async Task<Result<AuthenticatorSetupResponse>> HandleAsync(GetAuthenticatorKeyQuery request, CancellationToken cancellationToken)
    {
        if (await flow.PendingUserAsync() is not { TwoFactorEnabled: false } user || await flow.AuthenticatorDraftAsync() is not { } key)
        {
            return SignInFlow.NoPendingSignIn();
        }

        return new AuthenticatorSetupResponse(key, AuthenticatorQrCode.FormatKey(key), AuthenticatorQrCode.RenderSvg(AuthenticatorQrCode.BuildUri(user.Email!, key)));
    }
}
