using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// <see cref="IStepUp"/> by the refresh token family of the request's sign-in: the moment of its last confirmation, read
/// from the database for every request that asks (never from the token, which a parallel confirmation does not reach).
/// </summary>
/// <param name="currentUser">The current user (nobody in the server's own work).</param>
/// <param name="httpContextAccessor">The current request (its token names the sign-in).</param>
/// <param name="refreshTokens">The sign-ins.</param>
/// <param name="work">What a worker does for the person, confirmed as it was ordered; says nothing in a request.</param>
internal sealed class StepUp(ICurrentUser currentUser, IHttpContextAccessor httpContextAccessor, RefreshTokenStore refreshTokens, WorkConfirmation? work = null) : IStepUp
{
    /// <inheritdoc />
    public async Task<bool> IsConfirmedAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return false;
        }

        if (work is { IsConfirmed: true })
        {
            return true;
        }

        return httpContextAccessor.HttpContext?.User.SignInId is { } familyId
            && await refreshTokens.IsConfirmedAsync(familyId, userId, cancellationToken);
    }
}
