using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;

/// <summary>
/// Creates the key once (later requests show the same one).
/// </summary>
/// <param name="flow">The shared sign-in steps.</param>
internal sealed class GetAuthenticatorKeyHandler(SignInFlow flow) : IRequestHandler<GetAuthenticatorKeyQuery, Result<AuthenticatorSetupResponseDto>>
{
    /// <inheritdoc />
    public async Task<Result<AuthenticatorSetupResponseDto>> HandleAsync(GetAuthenticatorKeyQuery request, CancellationToken cancellationToken)
    {
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: false } user)
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (await flow.NeedsMailboxProofAsync(user))
        {
            return SignInFlow.EmailCodeRequired();
        }

        if (await flow.GetAuthenticatorDraftAsync() is not { } key)
        {
            return SignInFlow.NoPendingSignIn();
        }

        return AuthenticatorQrCode.Describe(user.Email!, key);
    }
}
