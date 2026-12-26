using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Has the authentication server renew the sign-ins of a web process, which holds no signing key. All it can ask for is the
/// successor of a refresh token a browser gave it: never a token for an account it names, nor one without the proof a bound
/// sign-in needs.
/// </summary>
/// <param name="server">The client of the authentication server.</param>
public sealed class RemoteSignInRenewals(AuthServerClient server) : ISignInRenewals
{
    /// <inheritdoc />
    public async Task<RenewalOutcome> RenewAsync(string refreshToken, int? provenGeneration, SignInClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (provenGeneration is not null)
        {
            throw new InvalidOperationException("A proof of a device's key is checked at the authentication server alone.");
        }

        // A text that is no refresh token at all is nobody's sign-in; the server would say the same.
        if (!RefreshToken.TryParse(refreshToken, out var signInId, out _))
        {
            return new RenewalOutcome(new RefreshResult(RefreshStatus.Invalid), null);
        }

        // The family and the audit trail keep and compare no more of the user agent than this.
        var userAgent = client.UserAgent is { Length: > RefreshTokenFamily.UserAgentMaxLength } agent ? agent[..RefreshTokenFamily.UserAgentMaxLength] : client.UserAgent;
        var response = await server.RenewAsync(new RenewalRequest(refreshToken, client.Address, userAgent), cancellationToken);
        return response.ToOutcome(signInId)
            ?? throw new SignInUnavailableException("The authentication server answered with a renewal that is not whole or not of this sign-in.");
    }
}
