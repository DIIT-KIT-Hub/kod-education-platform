using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// <see cref="IIdentityService"/> backed by <see cref="UserManager{TUser}"/>.
/// </summary>
/// <param name="userManager">The user manager.</param>
/// <param name="guards">The wrong passwords per address and device (an unlock forgets the address's).</param>
/// <param name="lockout">Counts wrong current passwords and confirmation codes atomically, before they are checked.</param>
internal sealed class IdentityService(UserManager<User> userManager, SignInGuardStore guards, AccountLockout lockout) : IIdentityService
{
    /// <inheritdoc />
    public async Task<Result> CreateAsync(User user)
        => ToResult(await userManager.CreateAsync(user));

    /// <inheritdoc />
    public async Task<Result> UpdateAsync(User user)
        => ToResult(await userManager.UpdateAsync(user));

    /// <inheritdoc />
    public async Task<Result> RemovePasswordAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        // A new invitation: the wrong activation codes of earlier ones no longer count.
        user.ResetActivationFailures();

        // The administrator vouches for the owner (review R1-W02): a lock of the second factor a guesser of the old
        // password left behind would keep the owner out after the activation, so it goes with the password, in the same
        // save, like an administrator's unlock. Whoever guessed the old password knows no password of the account now.
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        IdentityResult result;
        if (user.AwaitsActivation)
        {
            // Already waiting: only end the sign-ins.
            result = await userManager.UpdateSecurityStampAsync(user);
        }
        else
        {
            // RemovePasswordAsync also changes the security stamp, so every refresh token family of the user stops working.
            result = await userManager.RemovePasswordAsync(user);
        }

        if (result.Succeeded)
        {
            // The lock of new devices after guessing from everywhere, as an unlock forgets it.
            await guards.ForgetAsync(SignInGuardStore.AddressKey(user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email)), CancellationToken.None);
        }

        return ToResult(result);
    }

    /// <inheritdoc />
    public async Task<Result> ChangePasswordAsync(User user, string currentPassword, string newPassword)
    {
        // Wrong current passwords count toward the lockout, so a stolen session cannot be used to guess the password; the
        // attempt is counted before the password is checked, so parallel requests cannot pass the limit together.
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return Error.Validation(Texts.T("Забагато невдалих спроб. Спробуйте пізніше."), "identity");
        }

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Errors.Any(static e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
        }
        else
        {
            // A wrong current password that locks the account tells the owner (review R1-V03).
            await lockout.NotifyAsync(user, reservation, CancellationToken.None);
        }

        return ToResult(result);
    }

    /// <inheritdoc />
    public async Task<Result> ResetAuthenticatorAsync(User user)
    {
        var disabled = await userManager.SetTwoFactorEnabledAsync(user, false);
        if (!disabled.Succeeded)
        {
            return ToResult(disabled);
        }

        await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 0);
        return ToResult(await userManager.ResetAuthenticatorKeyAsync(user));
    }

    /// <inheritdoc />
    public Task InvalidateSessionsAsync(User user) => userManager.UpdateSecurityStampAsync(user);

    /// <inheritdoc />
    public async Task<bool> VerifyAuthenticatorCodeAsync(User user, string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        // Failed confirmations count toward the lockout like failed sign-ins, so a stolen session cannot guess codes; each
        // is counted before it is checked (review R1-Q01).
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return false;
        }

        var normalized = code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (await userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, normalized))
        {
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            await userManager.ResetAccessFailedCountAsync(user);
            return true;
        }

        // A wrong code that locks the account tells the owner (review R1-V03).
        await lockout.NotifyAsync(user, reservation, CancellationToken.None);
        return false;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user)
        => [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? []];

    /// <inheritdoc />
    public Task<int> CountRecoveryCodesAsync(User user) => userManager.CountRecoveryCodesAsync(user);

    /// <inheritdoc />
    public async Task UnlockAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);

        // The lock of unknown devices after guessing from everywhere, and the failures that led to it.
        await guards.ForgetAsync(SignInGuardStore.AddressKey(user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email)), CancellationToken.None);
    }

    /// <summary>
    /// Converts an Identity result into an application result.
    /// </summary>
    /// <param name="result">The Identity result.</param>
    /// <returns>The application result.</returns>
    private static Result ToResult(IdentityResult result)
        => result.Succeeded
            ? Result.Success()
            : Error.Validation(string.Join(" ", result.Errors.Select(static e => e.Description)), "identity");
}
