using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// The steps of a sign-in the slices share: the user who passed the password step (the short-lived <c>2fa+jwt</c>
/// cookie), the stable error codes the client relies on and the record of a completed sign-in.
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="userStore">The user store (saves an enrolled authenticator key).</param>
/// <param name="dataProtection">Encrypts the authenticator key being enrolled.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignInFlow(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    IUserStore<User> userStore,
    IDataProtectionProvider dataProtection,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a temporarily locked account.
    /// </summary>
    private const string LockedOutCode = "locked_out";

    /// <summary>
    /// The error code of a sign-in that has no pending password step (it expired or never happened).
    /// </summary>
    private const string NoPendingSignInCode = "no_pending_sign_in";

    /// <summary>
    /// Gets the answer to every failed password attempt.
    /// </summary>
    public static string GenericError => Texts.T("Неправильна електронна пошта або пароль. Після кількох невдалих спроб вхід тимчасово блокується.");

    /// <summary>
    /// Gets the protector of the authenticator key being enrolled.
    /// </summary>
    private IDataProtector DraftProtector => dataProtection.CreateProtector("ODC.Identity.AuthenticatorDraft.v1");

    /// <summary>
    /// Normalizes an authenticator code typed with spaces or a dash.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The digits.</returns>
    public static string NormalizeCode(string? code)
        => (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// The error of a temporarily locked account.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error LockedOut()
        => new(LockedOutCode, Texts.T("Вхід до облікового запису тимчасово заблоковано на 15 хвилин через кілька невдалих спроб. Спробуйте пізніше або зверніться до адміністратора."), ErrorType.Forbidden);

    /// <summary>
    /// The error of a missing password step.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NoPendingSignIn()
        => new(NoPendingSignInCode, Texts.T("Час на підтвердження входу минув. Увійдіть знову."), ErrorType.Unauthorized);

    /// <summary>
    /// Gets the active user who passed the password step.
    /// </summary>
    /// <returns>The user, or <see langword="null"/>.</returns>
    public async Task<User?> GetPendingUserAsync()
        => await signInManager.GetTwoFactorAuthenticationUserAsync() is { IsActive: true } user ? user : null;

    /// <summary>
    /// Gets the authenticator key being enrolled in this pending sign-in, creating it the first time. The key lives only
    /// in the pending sign-in (encrypted) until its first code is entered: every password step starts with a new key, and
    /// nobody learns a key the account will use later.
    /// </summary>
    /// <returns>The key, or <see langword="null"/> without a pending sign-in.</returns>
    public async Task<string?> GetAuthenticatorDraftAsync()
    {
        var context = signInManager.Context;
        var pending = await context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (pending.Principal is not { } principal)
        {
            return null;
        }

        if (ReadDraft(principal) is { } existing)
        {
            return existing;
        }

        var key = userManager.GenerateNewAuthenticatorKey();
        var identity = new ClaimsIdentity(principal.Claims.Where(static c => c.Type != AppClaimTypes.AuthenticatorDraft), principal.Identity?.AuthenticationType);
        identity.AddClaim(new Claim(AppClaimTypes.AuthenticatorDraft, DraftProtector.Protect(key)));
        await context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity), pending.Properties);
        return key;
    }

    /// <summary>
    /// Saves the authenticator key being enrolled to the account (not yet enabled), so its code can be checked.
    /// </summary>
    /// <param name="user">The pending user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when this pending sign-in has no key (the setup page was not opened).</returns>
    public async Task<bool> UseAuthenticatorDraftAsync(User user, CancellationToken cancellationToken)
    {
        var pending = await signInManager.Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (pending.Principal is null || ReadDraft(pending.Principal) is not { } key || userStore is not IUserAuthenticatorKeyStore<User> keys)
        {
            return false;
        }

        await keys.SetAuthenticatorKeyAsync(user, key, cancellationToken);
        return (await userManager.UpdateAsync(user)).Succeeded;
    }

    /// <summary>
    /// Locks an account for a while (password guessing from everywhere).
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="duration">How long.</param>
    /// <param name="reason">The audit details.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task LockAsync(User user, TimeSpan duration, string reason, CancellationToken cancellationToken)
    {
        await userManager.SetLockoutEnabledAsync(user, true);
        await userManager.SetLockoutEndDateAsync(user, timeProvider.GetUtcNow() + duration);
        await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, reason, cancellationToken);
    }

    /// <summary>
    /// Records a completed sign-in.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="method">How the user signed in (audit details).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when recorded.</returns>
    public async Task RecordSignInAsync(User user, string method, CancellationToken cancellationToken)
    {
        user.RecordSignIn(timeProvider.GetUtcNow());
        await userManager.UpdateAsync(user);
        await audit.WriteAsync(AuditActions.SignIn, user.Id, user.FullName, method, cancellationToken);
    }

    /// <summary>
    /// Reads the authenticator key being enrolled from a pending sign-in.
    /// </summary>
    /// <param name="pending">The pending sign-in.</param>
    /// <returns>The key, or <see langword="null"/> when there is none or it cannot be read.</returns>
    private string? ReadDraft(ClaimsPrincipal pending)
    {
        if (pending.FindFirst(AppClaimTypes.AuthenticatorDraft)?.Value is not { Length: > 0 } value)
        {
            return null;
        }

        try
        {
            return DraftProtector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
