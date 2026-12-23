using System.Globalization;
using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// The authenticator (TOTP) token provider. Unlike the default Identity provider it accepts a code only once: the last
/// accepted time step is stored per user and older or equal steps are rejected, so an intercepted code cannot be replayed
/// (OWASP ASVS 2.8.4). The tolerated clock drift is one step (±30 seconds) instead of two.
/// </summary>
/// <remarks>
/// The marker is saved with the account's concurrency stamp. A save that loses a race — another request used a code, or
/// a parallel attempt of a second factor changed the stamp (<see cref="AccountLockout"/>) — reads the account and its
/// marker again and checks the code again (<see cref="AccountSaves"/>, review R1-V04): a step the other request used
/// meanwhile stays refused, so of two parallel requests with the same code only one succeeds, while a right code that
/// only met a parallel attempt is accepted instead of counted as wrong.
/// </remarks>
/// <param name="timeProvider">The clock.</param>
/// <param name="saves">Saves the marker, checking the code again after a lost race.</param>
internal sealed class ReplayProtectedAuthenticatorTokenProvider(TimeProvider timeProvider, AccountSaves saves) : IUserTwoFactorTokenProvider<User>
{
    /// <summary>
    /// The token store provider of the replay marker.
    /// </summary>
    internal const string MarkerProvider = "[ODC]";

    /// <summary>
    /// The token name of the replay marker (the last accepted time step).
    /// </summary>
    internal const string MarkerName = "AuthenticatorLastStep";

    /// <inheritdoc />
    public async Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<User> manager, User user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        return !string.IsNullOrWhiteSpace(await manager.GetAuthenticatorKeyAsync(user));
    }

    /// <inheritdoc />
    public Task<string> GenerateAsync(string purpose, UserManager<User> manager, User user) => Task.FromResult(string.Empty);

    /// <inheritdoc />
    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<User> manager, User user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        var now = Totp.TimeStep(timeProvider.GetUtcNow());

        // Every attempt reads the key and the marker as they are now: after a lost race, the account as the database holds it.
        var saved = await saves.SaveAsync(user, () => AcceptAsync(manager, user, token, now), CancellationToken.None);
        return saved.Succeeded;
    }

    /// <summary>
    /// Accepts a code of the account's authenticator: finds the step of the window it belongs to, refuses one at or before
    /// the last step used, and saves the step as the marker.
    /// </summary>
    /// <param name="manager">The user manager.</param>
    /// <param name="user">The account.</param>
    /// <param name="code">The code.</param>
    /// <param name="now">The current time step.</param>
    /// <returns>The result of saving the marker, or a failure when the code is not accepted.</returns>
    private static async Task<IdentityResult> AcceptAsync(UserManager<User> manager, User user, string code, long now)
    {
        var key = await manager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key) || Totp.DecodeBase32(key) is not { } secret)
        {
            return IdentityResult.Failed();
        }

        var lastStep = long.TryParse(await manager.GetAuthenticationTokenAsync(user, MarkerProvider, MarkerName), NumberStyles.None, CultureInfo.InvariantCulture, out var stored)
            ? stored
            : long.MinValue;
        return Totp.FindStep(secret, code, now, lastStep) is { } step
            ? await manager.SetAuthenticationTokenAsync(user, MarkerProvider, MarkerName, step.ToString(CultureInfo.InvariantCulture))
            : IdentityResult.Failed();
    }
}
