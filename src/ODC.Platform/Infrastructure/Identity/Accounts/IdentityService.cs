using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// <see cref="IIdentityService"/> backed by <see cref="UserManager{TUser}"/>. Every change of the security settings is saved
/// through <see cref="AccountSaves"/>: a save that loses a race to a parallel attempt of a second factor (which changes the
/// account's concurrency stamp) is made again on the account as the database holds it (review R1-V04), so ending the
/// sessions or unlocking an account never fails silently while someone guesses its codes. A wrong current password or
/// confirmation code that locks the account is audited as a lock (review R1-W04), like a wrong code of a sign-in: without
/// e-mail the owner is told nothing of it, so the trail is where the growth of the locks shows.
/// </summary>
/// <remarks>
/// A change of the request person's own account holds only while the sign-in the request was authenticated with stands,
/// asked in the transaction of its save (<see cref="AccountSaves.SaveOwnAsync"/>, review R1-A02); an ended one throws
/// <see cref="SignInEndedException"/> (401). Ending sessions and lifting a lock ask nothing: they give an ended sign-in
/// nothing to keep.
/// </remarks>
/// <param name="db">The master database (the passkeys an administrator's reset removes).</param>
/// <param name="userManager">The user manager.</param>
/// <param name="guards">The wrong passwords per address and device (an unlock forgets the address's).</param>
/// <param name="lockout">Counts wrong current passwords and confirmation codes atomically, before they are checked.</param>
/// <param name="saves">Saves the account again after a lost race.</param>
/// <param name="audit">Audits the locks a wrong answer starts.</param>
/// <param name="activationRequests">The activation's lock of an address (a change made again after a lost race).</param>
internal sealed class IdentityService(
    MasterDbContext db,
    UserManager<User> userManager,
    SignInGuardStore guards,
    AccountLockout lockout,
    AccountSaves saves,
    IAuditLogger audit,
    IActivationRequests activationRequests) : IIdentityService
{
    /// <inheritdoc />
    public async Task<Result> CreateAsync(User user)
        => ToResult(await userManager.CreateAsync(user));

    /// <inheritdoc />
    public async Task<Result> UpdateAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        // The unsaved changes are made already and the caller may hold a transaction of its own, so the sign-in is only
        // asked about: a change of the account after it fails the save on the concurrency stamp (review R1-A02).
        await saves.EnsureSignInStandsAsync(user.Id, SignInLock.None, CancellationToken.None);
        return ToResult(await userManager.UpdateAsync(user));
    }

    /// <inheritdoc />
    public async Task<Result> UpdateAsync(User user, Func<Task<Result>> change)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(change);
        Result? refusal = null;
        var saved = await saves.SaveInTransactionAsync(
            user,
            async first =>
            {
                refusal = null;

                // The request person's own account: only while their sign-in stands, its family locked first (review R1-A02).
                await saves.EnsureSignInStandsAsync(user.Id, SignInLock.Family, CancellationToken.None);
                if (!first)
                {
                    // A check of an activation code changes the account under the lock of its address (it counts itself
                    // there), so waiting for that lock only when the requests are closed would find the account changed
                    // again and again while someone guesses. From the second run the lock comes first, then the account.
                    await activationRequests.LockAddressAsync(user.Email, CancellationToken.None);
                    await saves.RefreshAsync(user, CancellationToken.None);

                    // Asked again after the account was read again: a stamp an administrator set before that is on it now.
                    await saves.EnsureSignInStandsAsync(user.Id, SignInLock.None, CancellationToken.None);
                }

                var decided = await change();
                if (!decided.IsSuccess)
                {
                    refusal = decided;
                    return AccountSaves.Refused;
                }

                return await userManager.UpdateAsync(user);
            },
            CancellationToken.None);
        return refusal ?? ToResult(saved);
    }

    /// <inheritdoc />
    public async Task<Result> RemovePasswordAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var result = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                // A passkey would sign in past the reset: whoever added it, the administrator starts the account anew.
                await RemovePasskeysAsync(user);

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
                return await (user.AwaitsActivation ? userManager.UpdateSecurityStampAsync(user) : userManager.RemovePasswordAsync(user));
            },
            continues: false,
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

        await RefreshIfChangedAsync(user, reservation);
        IdentityResult result;
        try
        {
            result = await saves.SaveOwnAsync(user, () => userManager.ChangePasswordAsync(user, currentPassword, newPassword), continues: true, CancellationToken.None);
        }
        catch (SignInEndedException)
        {
            // Refused before a password was compared, or after the right one: the attempt does not count.
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            throw;
        }

        if (!result.Errors.Any(static e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
        }
        else
        {
            // A wrong current password that locks the account tells the owner (review R1-V03) and is audited (R1-W04).
            await LockedAsync(user, reservation, "Неправильний поточний пароль");
        }

        return ToResult(result);
    }

    /// <inheritdoc />
    public async Task<Result> ResetAuthenticatorAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var disabled = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                // The passkeys go with the authenticator, in the same save: both prove a device the owner may have lost.
                await RemovePasskeysAsync(user);
                return await userManager.SetTwoFactorEnabledAsync(user, false);
            },
            continues: false,
            CancellationToken.None);
        if (!disabled.Succeeded)
        {
            return ToResult(disabled);
        }

        // Identity answers null only when its save of the (no) codes failed.
        var dropped = await saves.SaveOwnAsync(
            user,
            async () => await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 0) is null ? AccountSaves.Conflict : IdentityResult.Success,
            continues: false,
            CancellationToken.None);
        if (!dropped.Succeeded)
        {
            return ToResult(dropped);
        }

        return ToResult(await saves.SaveOwnAsync(user, () => userManager.ResetAuthenticatorKeyAsync(user), continues: false, CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task InvalidateSessionsAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureEnded(user, await saves.SaveAsync(user, () => userManager.UpdateSecurityStampAsync(user), CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task EndOtherSessionsAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureEnded(user, await saves.SaveOwnAsync(user, () => userManager.UpdateSecurityStampAsync(user), continues: true, CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task<bool> VerifyAuthenticatorCodeAsync(User user, string code)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);

        // A sign-in that was ended uses up no code (review R1-A02); the change the code confirms asks again in its save.
        await saves.EnsureSignInStandsAsync(user.Id, SignInLock.None, CancellationToken.None);

        // Failed confirmations count toward the lockout like failed sign-ins, so a stolen session cannot guess codes; each
        // is counted before it is checked (review R1-Q01).
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return false;
        }

        await RefreshIfChangedAsync(user, reservation);
        var normalized = code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (await userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, normalized))
        {
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            await saves.SaveAsync(user, () => userManager.ResetAccessFailedCountAsync(user), CancellationToken.None);
            return true;
        }

        // A wrong code that locks the account tells the owner (review R1-V03) and is audited (review R1-W04).
        await LockedAsync(user, reservation, "Неправильний код підтвердження");
        return false;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user)
    {
        IReadOnlyList<string> codes = [];
        var saved = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                // Identity answers null only when its save of the new codes failed.
                codes = [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? []];
                return codes.Count > 0 ? IdentityResult.Success : AccountSaves.Conflict;
            },
            continues: false,
            CancellationToken.None);
        return saved.Succeeded ? codes : [];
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
    /// Fails closed when the new security stamp was not saved: the caller must not report sessions ended that were not
    /// (review R1-V04).
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="result">The result of the save.</param>
    private static void EnsureEnded(User user, IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"The sessions of account {user.Id} could not be ended: {string.Join(" ", result.Errors.Select(static e => e.Code))}");
        }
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

    /// <summary>
    /// Marks every passkey of an account removed; the next save of the account removes them.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>A task.</returns>
    private async Task RemovePasskeysAsync(User user)
        => db.Passkeys.RemoveRange(await db.Passkeys.Where(p => p.UserId == user.Id).ToListAsync(CancellationToken.None));

    /// <summary>
    /// Reads the account again when the reservation found it changed since the request read it (review R1-Y01): the
    /// answer is then checked, and the account saved, as the database holds it.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="reservation">The reservation of the attempt.</param>
    /// <returns>A task.</returns>
    private async Task RefreshIfChangedAsync(User user, LockoutReservation reservation)
    {
        if (!reservation.Current)
        {
            await saves.RefreshAsync(user, CancellationToken.None);
        }
    }

    /// <summary>
    /// After a wrong answer: when its reservation locked the account, tells the owner (review R1-V03) and writes the lock
    /// into the audit trail (review R1-W04), as a wrong code of a sign-in does.
    /// </summary>
    /// <param name="user">The account (with the values the lockout read from the database).</param>
    /// <param name="reservation">The reservation of the wrong answer.</param>
    /// <param name="context">What was being checked (audit details).</param>
    /// <returns>A task.</returns>
    private async Task LockedAsync(User user, LockoutReservation reservation, string context)
    {
        await lockout.NotifyAsync(user, reservation, CancellationToken.None);
        if (reservation.Locks)
        {
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, AccountLockout.LockDetails(user, context), CancellationToken.None);
        }
    }
}
