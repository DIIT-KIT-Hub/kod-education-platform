using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;

/// <summary>
/// Describes the pending sign-in.
/// </summary>
/// <param name="flow">The shared sign-in steps.</param>
internal sealed class GetPendingSignInHandler(SignInFlow flow) : IRequestHandler<GetPendingSignInQuery, Result<PendingSignInResponseDto>>
{
    /// <inheritdoc />
    public async Task<Result<PendingSignInResponseDto>> HandleAsync(GetPendingSignInQuery request, CancellationToken cancellationToken)
    {
        var user = await flow.GetPendingUserAsync();
        return user is null ? SignInFlow.NoPendingSignIn() : new PendingSignInResponseDto(user.TwoFactorEnabled);
    }
}
