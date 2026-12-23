using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Passwords;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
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
/// <param name="audit">Audits the locks a wrong answer starts; what a change adds to its save is taken back when it is not
/// saved.</param>
/// <param name="outbox">The e-mails a change adds to its save, taken back the same way.</param>
/// <param name="activationRequests">The activation's lock of an address (a change made again after a lost race).</param>
/// <param name="store">The user store (several changes of the second factor in one save).</param>
/// <param name="timeProvider">The clock (the codes of a new authenticator, the moment of a reset).</param>
internal sealed class IdentityService(
    MasterDbContext db,
    UserManager<User> userManager,
    SignInGuardStore guards,
    AccountLockout lockout,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IActivationRequests activationRequests,
    IUserStore<User> store,
    TimeProvider timeProvider) : IIdentityService
{
    /// <summary>
    /// The number of recovery codes of a set.
    /// </summary>
    private const int RecoveryCodeCount = 10;

    /// <summary>
    /// Gets the store as the cabinet's own class: it keeps the second factor's parts, which only a save of the manager writes.
    /// </summary>
    private ProtectedUserStore Store => (ProtectedUserStore)store;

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
    public Task<Result> UpdateAsync(User user, Func<Task<Result>> change) => ChangeAsync(user, change, userManager.UpdateAsync);

    /// <inheritdoc />
    public Task<Result> UpdateAndEndSessionsAsync(User user, Func<Task<Result>> change) => ChangeAsync(user, change, userManager.UpdateSecurityStampAsync);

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
            await guards.ForgetAuthenticatorCodesAsync(user.Id, CancellationToken.None);
        }

        return ToResult(result);
    }

    /// <inheritdoc />
    public async Task<Result> ChangePasswordAsync(User user, string currentPassword, string newPassword, Action? saving = null)
    {
        // Wrong current passwords count toward the lockout, so a stolen session cannot be used to guess the password; the
        // attempt is counted before the password is checked, so parallel requests cannot pass the limit together.
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return Error.Validation(Texts.T("Забагато невдалих спроб. Спробуйте пізніше."), "identity");
        }

        await RefreshIfChangedAsync(user, reservation);

        // The service of breached passwords is asked now (the validator remembers its answer): inside the save it would be
        // asked with the account's row locked in an open transaction.
        foreach (var breaches in userManager.PasswordValidators.OfType<PwnedPasswordValidator>())
        {
            await breaches.ValidateAsync(userManager, user, newPassword);
        }

        IdentityResult result;
        try
        {
            result = await saves.SaveOwnAsync(
                user,
                () =>
                {
                    AddTo(saving);
                    return userManager.ChangePasswordAsync(user, currentPassword, newPassword);
                },
                continues: true,
                CancellationToken.None);
        }
        catch (SignInEndedException)
        {
            // Refused before a password was compared, or after the right one: the attempt does not count.
            TakeBack(saving);
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            throw;
        }

        if (!result.Succeeded)
        {
            // Before anything else is saved: the count of the attempt, a lock's notice and its entry.
            TakeBack(saving);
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

        // One save (audit AUTH-02: three of them left a reset half done when the process died in between): whatever the
        // owner may have lost with the device goes together, and the new security stamp ends every sign-in.
        var result = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                await RemovePasskeysAsync(user);
                await Store.SetTwoFactorEnabledAsync(user, false, CancellationToken.None);
                await Store.ReplaceCodesAsync(user, [], CancellationToken.None);
                await Store.SetAuthenticatorKeyAsync(user, NewAuthenticatorKey(), CancellationToken.None);

                // From here the password alone connects no authenticator.
                user.RecordAuthenticatorReset(timeProvider.GetUtcNow());
                return await userManager.UpdateSecurityStampAsync(user);
            },
            continues: false,
            CancellationToken.None);
        if (result.Succeeded)
        {
            // A new enrolment has attempts of its own (review SF-4).
            await guards.ForgetAuthenticatorCodesAsync(user.Id, CancellationToken.None);
        }

        return ToResult(result);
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
        return await ConfirmAsync(
            user,
            () => userManager.VerifyTwoFactorTokenAsync(user, userManager.Options.Tokens.AuthenticatorTokenProvider, DigitsOf(code)));
    }

    /// <inheritdoc />
    public async Task<bool> UseRecoveryCodeAsync(User user, string code, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);
        return await ConfirmAsync(
            user,
            async () => (await saves.SaveOwnAsync(
                user,
                () =>
                {
                    AddTo(saving);
                    return userManager.RedeemTwoFactorRecoveryCodeAsync(user, code);
                },
                continues: false,
                CancellationToken.None)).Succeeded,
            saving);
    }

    /// <inheritdoc />
    public string NewAuthenticatorKey() => userManager.GenerateNewAuthenticatorKey();

    /// <inheritdoc />
    public async Task<(AuthenticatorReplacementOutcome Outcome, IReadOnlyList<string> RecoveryCodes)> ReplaceAuthenticatorAsync(User user, AuthenticatorReplacement replacement, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(replacement);
        long? step = null;
        var right = await ConfirmAsync(
            user,
            () =>
            {
                step = NewAuthenticator.FindStep(replacement.Key, DigitsOf(replacement.Code), timeProvider.GetUtcNow());
                return Task.FromResult(step is not null);
            });
        if (!right)
        {
            return (AuthenticatorReplacementOutcome.WrongCode, []);
        }

        IReadOnlyList<string> codes = [];
        var saved = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                // Decided on the account as it is now: a stamp set since the confirmation — a replacement made with the same
                // key already, a new password, an administrator's reset — takes the confirmation with it, so a key opens
                // an account once.
                if (!user.TwoFactorEnabled || JwtTokenService.StampFingerprint(user.SecurityStamp) != replacement.StampFingerprint)
                {
                    return AccountSaves.Refused;
                }

                AddTo(saving);
                codes = [.. Enumerable.Range(0, RecoveryCodeCount).Select(static _ => RecoveryCode.New())];
                await NewAuthenticator.SetAsync(Store, user, replacement.Key, step!.Value, CancellationToken.None);
                await Store.ReplaceCodesAsync(user, codes, CancellationToken.None);
                return await userManager.UpdateSecurityStampAsync(user);
            },
            continues: true,
            CancellationToken.None);
        if (saved.Succeeded)
        {
            return (AuthenticatorReplacementOutcome.Replaced, codes);
        }

        TakeBack(saving);
        return (AuthenticatorReplacementOutcome.Superseded, []);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user, Action? saving = null)
    {
        IReadOnlyList<string> codes = [];
        var saved = await saves.SaveOwnAsync(
            user,
            async () =>
            {
                AddTo(saving);

                // Identity answers null only when its save of the new codes failed.
                codes = [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) ?? []];
                return codes.Count > 0 ? IdentityResult.Success : AccountSaves.Conflict;
            },
            continues: false,
            CancellationToken.None);
        if (saved.Succeeded)
        {
            return codes;
        }

        TakeBack(saving);
        return [];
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

        // The lock of unknown devices after guessing from everywhere, and the failures that led to it; the codes of an
        // enrolment after a reset too (review SF-4).
        await guards.ForgetAsync(SignInGuardStore.AddressKey(user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email)), CancellationToken.None);
        await guards.ForgetAuthenticatorCodesAsync(user.Id, CancellationToken.None);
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
    /// The digits of a code typed with spaces or dashes.
    /// </summary>
    /// <param name="code">The typed code.</param>
    /// <returns>The code without them.</returns>
    private static string DigitsOf(string code)
        => code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// Has the caller add what an attempt writes with its save, after what a former attempt added is taken back.
    /// </summary>
    /// <param name="saving">Adds it, or <see langword="null"/>.</param>
    private void AddTo(Action? saving)
    {
        TakeBack(saving);
        saving?.Invoke();
    }

    /// <summary>
    /// Takes back what the caller added to a save that was not made; without anything added, nothing of the request's.
    /// </summary>
    /// <param name="saving">What adds it, or <see langword="null"/>.</param>
    private void TakeBack(Action? saving)
    {
        if (saving is not null)
        {
            outbox.Discard();
            audit.Discard();
        }
    }

    /// <summary>
    /// Checks a code that confirms a sensitive action of the account's owner. A wrong one counts toward the lockout like a
    /// failed sign-in, so a stolen session cannot guess codes; each is counted before it is checked (review R1-Q01).
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="check">Checks the code on the account as it is now.</param>
    /// <param name="saving">What the check adds to its save, taken back when the code is wrong.</param>
    /// <returns>Whether the code was right (<see langword="false"/> also while the account is locked out).</returns>
    private async Task<bool> ConfirmAsync(User user, Func<Task<bool>> check, Action? saving = null)
    {
        // A sign-in that was ended uses up no code (review R1-A02); the change the code confirms asks again in its save.
        await saves.EnsureSignInStandsAsync(user.Id, SignInLock.None, CancellationToken.None);
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return false;
        }

        await RefreshIfChangedAsync(user, reservation);
        bool right;
        try
        {
            right = await check();
        }
        catch (SignInEndedException)
        {
            // Refused before a code was compared, or after the right one: the attempt does not count.
            TakeBack(saving);
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            throw;
        }

        if (right)
        {
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            await saves.SaveAsync(user, () => userManager.ResetAccessFailedCountAsync(user), CancellationToken.None);
            return true;
        }

        TakeBack(saving);

        // A wrong code that locks the account tells the owner (review R1-V03) and is audited (review R1-W04).
        await LockedAsync(user, reservation, "Неправильний код підтвердження");
        return false;
    }

    /// <summary>
    /// Makes a change of an account and saves it in one transaction, again on the account read again after a lost race.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="change">Makes the change, or refuses it.</param>
    /// <param name="save">Saves the account: as it is, or with a new security stamp.</param>
    /// <returns>The result.</returns>
    private async Task<Result> ChangeAsync(User user, Func<Task<Result>> change, Func<User, Task<IdentityResult>> save)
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

                return await save(user);
            },
            CancellationToken.None);
        return refusal ?? ToResult(saved);
    }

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
