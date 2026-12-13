using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// <see cref="IIdentityService"/> backed by <see cref="UserManager{TUser}"/>. Every change of the security settings is saved
/// through <see cref="AccountSaves"/>: a save that loses a race to a parallel attempt of a second factor (which changes the
/// account's concurrency stamp) is made again on the account as the database holds it (review R1-V04), so ending the
/// sessions or unlocking an account never fails silently while someone guesses its codes.
/// </summary>
/// <param name="userManager">The user manager.</param>
/// <param name="guards">The wrong passwords per address and device (an unlock forgets the address's).</param>
/// <param name="lockout">Counts wrong current passwords and confirmation codes atomically, before they are checked.</param>
/// <param name="saves">Saves the account again after a lost race.</param>
internal sealed class IdentityService(UserManager<User> userManager, SignInGuardStore guards, AccountLockout lockout, AccountSaves saves) : IIdentityService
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
        var result = await saves.SaveAsync(
            user,
            () =>
            {
                // A new invitation: the wrong activation codes of earlier ones no longer count.
                user.ResetActivationFailures();

                // The administrator vouches for the owner (review R1-W02): a lock of the second factor a guesser of the
                // old password left behind would keep the owner out after the activation, so it goes with the password,
                // in the same save, like an administrator's unlock. Whoever guessed the old password knows no password of
                // the account now.
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;

                // Already waiting: only end the sign-ins. RemovePasswordAsync also changes the security stamp, so every
                // refresh token family of the user stops working.
                return user.AwaitsActivation ? userManager.UpdateSecurityStampAsync(user) : userManager.RemovePasswordAsync(user);
            },
            CancellationToken.None);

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

        var result = await saves.SaveAsync(user, () => userManager.ChangePasswordAsync(user, currentPassword, newPassword), CancellationToken.None);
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
        var disabled = await saves.SaveAsync(user, () => userManager.SetTwoFactorEnabledAsync(user, false), CancellationToken.None);
        if (!disabled.Succeeded)
        {
            return ToResult(disabled);
        }

        // Identity answers null only when its save of the (no) codes failed.
        var dropped = await saves.SaveAsync(
            user,
            async () => await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 0) is null ? AccountSaves.Conflict : IdentityResult.Success,
            CancellationToken.None);
        if (!dropped.Succeeded)
        {
            return ToResult(dropped);
        }

        return ToResult(await saves.SaveAsync(user, () => userManager.ResetAuthenticatorKeyAsync(user), CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task InvalidateSessionsAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var result = await saves.SaveAsync(user, () => userManager.UpdateSecurityStampAsync(user), CancellationToken.None);
        if (!result.Succeeded)
        {
            // Fail closed: the caller must not report sessions ended that were not (review R1-V04).
            throw new InvalidOperationException($"The sessions of account {user.Id} could not be ended: {string.Join(" ", result.Errors.Select(static e => e.Code))}");
        }
    }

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
            await saves.SaveAsync(user, () => userManager.ResetAccessFailedCountAsync(user), CancellationToken.None);
            return true;
        }

        // A wrong code that locks the account tells the owner (review R1-V03).
        await lockout.NotifyAsync(user, reservation, CancellationToken.None);
        return false;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user)
    {
        IReadOnlyList<string> codes = [];
        await saves.SaveAsync(
            user,
            async () =>
            {
                // Identity answers null only when its save of the new codes failed.
                codes = [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? []];
                return codes.Count > 0 ? IdentityResult.Success : AccountSaves.Conflict;
            },
            CancellationToken.None);
        return codes;
    }

    /// <inheritdoc />
    public Task<int> CountRecoveryCodesAsync(User user) => userManager.CountRecoveryCodesAsync(user);

    /// <inheritdoc />
    public async Task UnlockAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var result = await saves.SaveAsync(
            user,
            () =>
            {
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                return userManager.UpdateAsync(user);
            },
            CancellationToken.None);
        if (!result.Succeeded)
        {
            // Fail closed: the administrator must not be told the account is unlocked when it is not (review R1-V04).
            throw new InvalidOperationException($"Account {user.Id} could not be unlocked: {string.Join(" ", result.Errors.Select(static e => e.Code))}");
        }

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
