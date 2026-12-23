using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Identity;

/// <summary>
/// Credential operations backed by ASP.NET Core Identity. A change of the request person's own account holds only while
/// the sign-in the request was authenticated with stands (review R1-A02): when an administrator ended it meanwhile, every
/// method but <see cref="InvalidateSessionsAsync"/> and <see cref="UnlockAsync"/> throws and saves nothing, and the API
/// answers 401.
/// </summary>
public interface IIdentityService
{
    /// <summary>
    /// Creates an account without a password: the owner activates it from the sign-in page.
    /// </summary>
    /// <param name="user">The new user.</param>
    /// <returns>The result.</returns>
    Task<Result> CreateAsync(User user);

    /// <summary>
    /// Validates and saves changes of an existing account. Active sessions pick up new permissions at their next
    /// periodic validation (at most one minute later).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The result.</returns>
    Task<Result> UpdateAsync(User user);

    /// <summary>
    /// Makes a change of an existing account and saves it like <see cref="UpdateAsync(User)"/>; when the save loses a race
    /// to another change of the account (a parallel attempt of a second factor, an administrator), reads the account again
    /// and makes the change again on it (review R1-Y04), so the change decides on the account as the database holds it and
    /// never writes back what another request changed. The change and the save run in one transaction of the master database:
    /// a statement the change executes at once (closing the activation requests of a former address, review R1-X02) is
    /// undone with a refused change or a lost race.
    /// </summary>
    /// <param name="user">The user (tracked by the request).</param>
    /// <param name="change">Makes the change on the account as it is now (without saving it); a failure refuses the change
    /// and is returned. It may run more than once: it must decide everything again from the account.</param>
    /// <returns>The result.</returns>
    Task<Result> UpdateAsync(User user, Func<Task<Result>> change);

    /// <summary>
    /// Makes a change like <see cref="UpdateAsync(User, Func{Task{Result}})"/> and ends every sign-in of the account like
    /// <see cref="InvalidateSessionsAsync"/>, in one save (review SF-9: an account blocked by one save and its sign-ins
    /// ended by another kept them when the process died in between).
    /// </summary>
    /// <param name="user">The user (tracked by the request).</param>
    /// <param name="change">Makes the change on the account as it is now (without saving it); a failure refuses the change
    /// and is returned, and no sign-in ends.</param>
    /// <returns>The result.</returns>
    Task<Result> UpdateAndEndSessionsAsync(User user, Func<Task<Result>> change);

    /// <summary>
    /// Removes the password and ends every sign-in: the account waits for activation again (the owner proves the e-mail
    /// and chooses a new password; an enrolled authenticator stays and is asked for). The administrator vouches for the
    /// owner, so the locks a guesser of the old password left behind are lifted as <see cref="UnlockAsync"/> lifts them
    /// (review R1-W02): the second-factor lockout with its count of wrong answers in a row, in the save that removes the
    /// password, and the lock of new devices of the address.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The result.</returns>
    Task<Result> RemovePasswordAsync(User user);

    /// <summary>
    /// Changes the password after verifying the current one.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The new password.</param>
    /// <param name="saving">Adds what the save of the change writes with it (the audit entry, the notice); called in every
    /// attempt, and what it added to one that was not saved is taken back.</param>
    /// <returns>The result.</returns>
    Task<Result> ChangePasswordAsync(User user, string currentPassword, string newPassword, Action? saving = null);

    /// <summary>
    /// Disables two-factor authentication, drops the recovery codes and the passkeys and resets the authenticator key, in one
    /// save; the user re-enrolls at the next sign-in.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The result.</returns>
    Task<Result> ResetAuthenticatorAsync(User user);

    /// <summary>
    /// Changes the security stamp: every refresh token family bound to the old stamp stops, and a changing request of such a
    /// sign-in is refused at once (reads keep working with an issued access token until it expires, at most five minutes).
    /// A save that races a parallel change of the account is made again (review R1-V04); one that still cannot be saved
    /// throws, so no caller reports sessions ended that were not.
    /// </summary>
    /// <param name="user">The user (saved: unsaved changes of it are lost if the save is made again).</param>
    /// <returns>A task that completes when the stamp is changed.</returns>
    /// <exception cref="InvalidOperationException">The stamp could not be saved.</exception>
    Task InvalidateSessionsAsync(User user);

    /// <summary>
    /// Ends every sign-in of the request person's own account but the one the request was authenticated with ("sign out on
    /// other devices"): a new security stamp, like <see cref="InvalidateSessionsAsync"/>, with this browser's sign-in bound
    /// to it in the same save (review R1-A03: two changes of the stamp at once from one browser signed it out).
    /// </summary>
    /// <param name="user">The current user (saved: unsaved changes of it are lost if the save is made again).</param>
    /// <returns>A task that completes when the stamp is changed.</returns>
    /// <exception cref="InvalidOperationException">The stamp could not be saved, or the sign-in of the request was ended
    /// meanwhile (review R1-A02).</exception>
    Task EndOtherSessionsAsync(User user);

    /// <summary>
    /// Verifies a code of the user's authenticator app (step-up confirmation of sensitive actions).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="code">The 6-digit code.</param>
    /// <returns><see langword="true"/> when the code is valid and was not used before.</returns>
    Task<bool> VerifyAuthenticatorCodeAsync(User user, string code);

    /// <summary>
    /// Generates a new set of recovery codes.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="saving">Adds what the save writes with the codes, like that of <see cref="ChangePasswordAsync"/>.</param>
    /// <returns>The recovery codes; none when they could not be saved (the former codes stay then).</returns>
    Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user, Action? saving = null);

    /// <summary>
    /// Uses up a recovery code as the confirmation of a sensitive action (the authenticator is lost), counted toward the
    /// lockout like a code of the authenticator.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="code">The recovery code.</param>
    /// <param name="saving">Adds what the save writes with the used code, like that of <see cref="ChangePasswordAsync"/>.</param>
    /// <returns><see langword="true"/> when it was one of the unused codes.</returns>
    Task<bool> UseRecoveryCodeAsync(User user, string code, Action? saving = null);

    /// <summary>
    /// Makes a key for a new authenticator; nothing is saved.
    /// </summary>
    /// <returns>The key (Base32).</returns>
    string NewAuthenticatorKey();

    /// <summary>
    /// Moves the second factor of the request person's own account to a new authenticator with the first code of it: the key,
    /// new recovery codes and a new security stamp in one save, so every other sign-in ends and this browser's goes on. The
    /// code counts toward the lockout like any other. The passkeys stay: the owner lists and removes them.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="replacement">The new key, its first code and the security stamp the replacement was confirmed under.</param>
    /// <param name="saving">Adds what the save writes with the key, like that of <see cref="ChangePasswordAsync"/>.</param>
    /// <returns>The new recovery codes, or how the replacement was refused.</returns>
    Task<(AuthenticatorReplacementOutcome Outcome, IReadOnlyList<string> RecoveryCodes)> ReplaceAuthenticatorAsync(User user, AuthenticatorReplacement replacement, Action? saving = null);

    /// <summary>
    /// Gets the number of unused recovery codes.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The count.</returns>
    Task<int> CountRecoveryCodesAsync(User user);

    /// <summary>
    /// Removes a lockout and forgets the wrong codes in a row and the address's lock of new devices. A save that races a
    /// parallel attempt is made again (review R1-V04); one that still cannot be saved throws.
    /// </summary>
    /// <param name="user">The user (saved: unsaved changes of it are lost if the save is made again).</param>
    /// <returns>A task that completes when the lockout is removed.</returns>
    /// <exception cref="InvalidOperationException">The account could not be saved.</exception>
    Task UnlockAsync(User user);
}
