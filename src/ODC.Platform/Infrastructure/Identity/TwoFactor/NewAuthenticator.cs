using System.Globalization;
using Microsoft.AspNetCore.Identity;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// An authenticator being connected: its first code is checked against a key the account does not have yet, and the key goes
/// to the account only with that code (review SF-8), in the save that enables or replaces the authenticator.
/// </summary>
public static class NewAuthenticator
{
    /// <summary>
    /// Finds the time step the first code of a new key belongs to. The key has no used step yet; the caller counts the
    /// attempt.
    /// </summary>
    /// <param name="key">The new key (Base32).</param>
    /// <param name="code">The typed code: its digits.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The step, or <see langword="null"/> when the code is not the key's.</returns>
    public static long? FindStep(string key, string code, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Totp.DecodeBase32(key) is { } secret ? Totp.FindStep(secret, code, Totp.TimeStep(now), long.MinValue) : null;
    }

    /// <summary>
    /// Puts a new key on the account with the step of its first code, which is not accepted again; the steps of a former key
    /// say nothing of the new one. Nothing is saved here: the caller's save writes it.
    /// </summary>
    /// <param name="store">The cabinet's user store.</param>
    /// <param name="user">The account.</param>
    /// <param name="key">The new key.</param>
    /// <param name="step">The step of the code just used (<see cref="FindStep"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task SetAsync(IUserStore<User> store, User user, string key, long step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        await ((IUserAuthenticatorKeyStore<User>)store).SetAuthenticatorKeyAsync(user, key, cancellationToken);
        await ((IUserAuthenticationTokenStore<User>)store).SetTokenAsync(
            user,
            ReplayProtectedAuthenticatorTokenProvider.MarkerProvider,
            ReplayProtectedAuthenticatorTokenProvider.MarkerName,
            step.ToString(CultureInfo.InvariantCulture),
            cancellationToken);
    }
}
