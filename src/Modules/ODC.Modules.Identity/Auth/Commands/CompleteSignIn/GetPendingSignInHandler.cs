using ODC.Platform.Messaging;
using ODC.SharedKernel;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// Describes the pending sign-in.
/// </summary>
/// <param name="flow">The shared sign-in steps.</param>
internal sealed class GetPendingSignInHandler(SignInFlow flow) : IRequestHandler<GetPendingSignInQuery, Result<PendingSignInResponse>>
{
    /// <inheritdoc />
    public async Task<Result<PendingSignInResponse>> HandleAsync(GetPendingSignInQuery request, CancellationToken cancellationToken)
    {
        var user = await flow.PendingUserAsync();
        return user is null ? SignInFlow.NoPendingSignIn() : new PendingSignInResponse(user.TwoFactorEnabled);
    }
}
