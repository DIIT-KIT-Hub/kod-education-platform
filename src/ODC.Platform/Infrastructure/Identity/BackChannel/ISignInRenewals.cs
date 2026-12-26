namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Rotates a refresh token and issues the access token that follows: in this process when it holds the signing key
/// (<see cref="LocalSignInRenewals"/>), else at the authentication server (<see cref="RemoteSignInRenewals"/>). The cookies of
/// the browser are the caller's (<see cref="Authentication.SignInRenewal"/>).
/// </summary>
public interface ISignInRenewals
{
    /// <summary>
    /// Renews the sign-in of a refresh token.
    /// </summary>
    /// <param name="refreshToken">The refresh token from the cookie.</param>
    /// <param name="provenGeneration">What a proof of the device's key answers for
    /// (<see cref="Tokens.RefreshTokenStore.RefreshAsync"/>).</param>
    /// <param name="client">The browser that sent it.</param>
    /// <param name="cancellationToken">The cancellation token of the request.</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="SignInUnavailableException">The authentication server gave no answer.</exception>
    Task<RenewalOutcome> RenewAsync(string refreshToken, int? provenGeneration, SignInClient client, CancellationToken cancellationToken);
}
