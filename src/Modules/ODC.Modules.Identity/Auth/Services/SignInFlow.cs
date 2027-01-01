using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// The steps of a sign-in the slices share: the user who passed the password step (the short-lived <c>2fa+jwt</c>
/// cookie), held by one request at a time while its second factor is checked (<see cref="HoldAsync"/>), the check of
/// the second factor against the account's lockout (<see cref="CheckAsync"/>), its completion, the stable error codes the
/// client relies on and the record of a completed sign-in.
/// </summary>
/// <param name="db">The master database (the passkey signing in, the provider a sign-in began at).</param>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="userStore">The user store (saves an enrolled authenticator key).</param>
/// <param name="dataProtection">Encrypts the authenticator key being enrolled.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="redemptions">The uses of the pending sign-ins' tokens.</param>
/// <param name="lockout">Counts the wrong codes of an account atomically, before they are checked.</param>
/// <param name="devices">The browsers that signed in successfully.</param>
/// <param name="saves">Saves the account again after a parallel attempt changed it (review R1-V04).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignInFlow(
    MasterDbContext db,
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    IUserStore<User> userStore,
    IDataProtectionProvider dataProtection,
    IAuditLogger audit,
    TwoFactorRedemptions redemptions,
    AccountLockout lockout,
    KnownDevices devices,
    AccountSaves saves,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of an account or address that asked for too many e-mailed codes.
    /// </summary>
    public const string TooManyCodesCode = "too_many_codes";

    /// <summary>
    /// The error code of a pending sign-in another request of it is completing.
    /// </summary>
    private const string BusyCode = "sign_in_busy";

    /// <summary>
    /// The error code of a temporarily locked account.
    /// </summary>
    private const string LockedOutCode = "locked_out";

    /// <summary>
    /// The error code of a sign-in that has no pending password step (it expired or never happened).
    /// </summary>
    private const string NoPendingSignInCode = "no_pending_sign_in";

    /// <summary>
    /// The error code of an authenticator that needs the code e-mailed to the account's address first (audit AUTH-02).
    /// </summary>
    private const string EmailCodeRequiredCode = "email_code_required";

    /// <summary>
    /// Gets the answer to every failed password attempt.
    /// </summary>
    public static string GenericError => Texts.T("Неправильна електронна пошта або пароль. Після кількох невдалих спроб вхід тимчасово блокується.");

    /// <summary>
    /// Gets the network the request comes from (an IPv4 address or an IPv6 /48), by which the codes of an enrolment are counted.
    /// </summary>
    public string Source => ClientAddress.SubscriberKey(signInManager.Context.Connection.RemoteIpAddress?.ToString());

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
    /// The answer to a correct password: what the sign-in goes on with.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The code of the authenticator, or its enrollment when the account has none.</returns>
    public static LoginResponseDto NextStep(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new LoginResponseDto(user.TwoFactorEnabled ? SignInStep.TwoFactor : SignInStep.Setup);
    }

    /// <summary>
    /// The error of a temporarily locked account.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error LockedOut()
        => new(LockedOutCode, Texts.T("Вхід до облікового запису тимчасово заблоковано через кілька невдалих спроб; кожне наступне блокування триває вдвічі довше. Спробуйте пізніше або зверніться до адміністратора."), ErrorType.Forbidden);

    /// <summary>
    /// Describes a lock for the audit trail: the wrong answers in a row and the end of the lock (review R1-V03).
    /// </summary>
    /// <param name="user">The account (with the values the lockout read from the database).</param>
    /// <param name="context">What was being checked, or <see langword="null"/>.</param>
    /// <returns>The details.</returns>
    public static string LockDetails(User user, string? context = null) => AccountLockout.LockDetails(user, context);

    /// <summary>
    /// The error of a missing password step.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NoPendingSignIn()
        => new(NoPendingSignInCode, Texts.T("Час на підтвердження входу минув. Увійдіть знову."), ErrorType.Unauthorized);

    /// <summary>
    /// The error of an authenticator that cannot be connected before the owner proved the mailbox.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error EmailCodeRequired()
        => new(EmailCodeRequiredCode, Texts.T("Адміністратор скинув автентифікатор цього облікового запису. Щоб підключити новий, спершу введіть код із листа на адресу облікового запису."), ErrorType.Forbidden);

    /// <summary>
    /// The error of a pending sign-in another request of it is checking right now.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new(BusyCode, Texts.T("Попередня спроба входу ще перевіряється. Зачекайте кілька секунд і спробуйте знову."), ErrorType.Conflict);

    /// <summary>
    /// Gets the active user who passed the password step.
    /// </summary>
    /// <returns>The user, or <see langword="null"/>.</returns>
    public async Task<User?> GetPendingUserAsync()
        => await signInManager.GetTwoFactorAuthenticationUserAsync() is { IsActive: true } user ? user : null;

    /// <summary>
    /// Holds the pending sign-in for this request while its second factor is checked (review I1): of parallel requests
    /// of one pending sign-in only one checks a code at a time, and a pending sign-in that was completed is never
    /// accepted again. The request is marked as the one that completes it, so ending it must redeem its token.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held sign-in, or an error (no pending sign-in, another request holds it).</returns>
    public async Task<Result<PendingSecondFactor>> HoldAsync(CancellationToken cancellationToken)
    {
        var context = signInManager.Context;
        var pending = await context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (JwtTokenService.ReadPendingToken(pending.Principal?.Identity as ClaimsIdentity) is not { } token
            || await GetPendingUserAsync() is not { SecurityStamp: { } stamp } user
            || pending.Principal!.FindFirstValue(AppClaimTypes.PendingStamp) != JwtTokenService.StampFingerprint(stamp))
        {
            return NoPendingSignIn();
        }

        switch (await redemptions.HoldAsync(token.Id, token.ExpiresAt, cancellationToken))
        {
            case TwoFactorHold.Held:
                TwoFactorRedemptions.Require(context);

                // Identity keeps in the token which external login the first step was; the cabinet's own password leaves none.
                return new PendingSecondFactor(user, token, stamp, pending.Principal!.FindFirstValue(ClaimTypes.AuthenticationMethod));
            case TwoFactorHold.Busy:
                return Busy();
            default:
                return NoPendingSignIn();
        }
    }

    /// <summary>
    /// Gives a held pending sign-in back after a wrong code (the next try may hold it at once). A completed one stays
    /// redeemed.
    /// </summary>
    /// <param name="pending">The held sign-in.</param>
    /// <returns>A task.</returns>
    public async Task ReleaseAsync(PendingSecondFactor pending)
    {
        ArgumentNullException.ThrowIfNull(pending);

        // Not the request's token: a cancelled request must still give its hold back.
        await redemptions.ReleaseAsync(pending.Token.Id, CancellationToken.None);
    }

    /// <summary>
    /// Whether a held pending sign-in still stands on the account as the request knows it now: the account may sign in
    /// (active, with a password) and still has the security stamp the sign-in is bound to. Asked after everything that may
    /// have read the account again — a lost race, an attempt that found the account changed —, because the account read
    /// again carries the new stamp of whoever changed it: an administrator who reset the password or ended the sessions
    /// ended this sign-in too (review R1-Z01: the request took the new stamp for its own and issued a session that survived
    /// the reset).
    /// </summary>
    /// <param name="pending">The held sign-in.</param>
    /// <returns><see langword="true"/> while it stands.</returns>
    public async Task<bool> StandsAsync(PendingSecondFactor pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return await StampStandsAsync(pending.User, pending.Stamp);
    }

    /// <summary>
    /// Checks the second factor of a held pending sign-in against the account's limit of wrong codes (review R1-Q01): the
    /// attempt is counted on the account in the database before the code is checked, refused while the account is
    /// locked out, and taken back when the code is right. The count belongs to the account, not to the pending sign-in:
    /// parallel requests — of one pending sign-in or of many, a new one for every right password — check at most
    /// <see cref="LockoutOptions.MaxFailedAccessAttempts"/> codes together, and a right password resets nothing. A wrong
    /// code that locks the account tells the owner by e-mail (<see cref="AccountLockout.NotifyAsync"/>, review R1-V03).
    /// When the reservation finds the account changed since the request read it (an administrator blocked it, reset its
    /// password or ended its sessions meanwhile: <see cref="LockoutReservation.Current"/>), the account is read again
    /// before the code is checked (review R1-Y01), so the code and the sign-in are decided on the account as it is, and
    /// no save of the request writes the state it read over the change. A pending sign-in such a change ended is over
    /// (<see cref="StandsAsync"/>, review R1-Z01): asked before the code is checked and again after, since the check itself
    /// saves the account and may read it again.
    /// </summary>
    /// <param name="pending">The held sign-in.</param>
    /// <param name="verify">Checks the code (without counting anything).</param>
    /// <param name="cancellationToken">The cancellation token, until the attempt is counted.</param>
    /// <returns>The outcome.</returns>
    public async Task<SecondFactorOutcome> CheckAsync(PendingSecondFactor pending, Func<Task<bool>> verify, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(verify);
        var user = pending.User;

        // The last moment the client may take the attempt back: once it is counted, it is decided and audited whether or not
        // the connection still stands (review R1-C01).
        cancellationToken.ThrowIfCancellationRequested();
        var reservation = await lockout.ReserveAsync(user, CancellationToken.None);
        if (!reservation.Allowed)
        {
            return SecondFactorOutcome.LockedOut;
        }

        if (!reservation.Current)
        {
            await saves.RefreshAsync(user, CancellationToken.None);
        }

        var stands = await StandsAsync(pending);
        var right = stands && await verify();
        stands = stands && await StandsAsync(pending);
        if (right || !stands)
        {
            // Not the request's token: the code was right (or opens nothing any more), a cancelled request must not leave a
            // failure behind.
            await lockout.ReleaseAsync(user, reservation, CancellationToken.None);
            return stands ? SecondFactorOutcome.Right : SecondFactorOutcome.Ended;
        }

        if (!reservation.Locks)
        {
            // Not the request's token either. The owner's own browser tells nobody anything new, and neither does a first
            // code of an authenticator being connected (audit AUTH-03).
            if (user.TwoFactorEnabled && devices.Find(user.Id) is null)
            {
                await lockout.NotifyWrongCodeAsync(user, CancellationToken.None);
            }

            return SecondFactorOutcome.Wrong;
        }

        // Not the request's token: the lock is in place, its notice must not be lost with a cancelled request.
        await lockout.NotifyAsync(user, reservation, CancellationToken.None);
        return SecondFactorOutcome.LockedOut;
    }

    /// <summary>
    /// Completes a held pending sign-in whose second factor was right: the pending sign-in ends first (its token is
    /// redeemed, <see cref="EndPendingAsync"/>), then the session is issued with the multi-factor method and the sign-in
    /// recorded. A request that lost the race to another one (its hold's lease ran out while the other completed the same
    /// sign-in) or whose token expired since the hold issues no session and is told there is no pending sign-in (401
    /// <c>no_pending_sign_in</c>; review R1-Q05: it answered 500). A pending sign-in that no longer stands — the account
    /// blocked, its password reset or its sessions ended while the code was checked, which read the account again (reviews
    /// R1-Y01, R1-Z01) — issues no session either, and neither does one ended after that last look: the session begins only
    /// while the account has the stamp of this sign-in (<see cref="IssueAsync"/>).
    /// </summary>
    /// <param name="pending">The held sign-in.</param>
    /// <param name="rememberMe">Whether the session outlives the browser.</param>
    /// <param name="factor">What the second factor was (audit details).</param>
    /// <returns>The result.</returns>
    public async Task<Result> CompleteAsync(PendingSecondFactor pending, bool rememberMe, string factor)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (!await StandsAsync(pending) || !await EndPendingAsync() || !await IssueAsync(pending, rememberMe))
        {
            return NoPendingSignIn();
        }

        await RecordSignInAsync(pending, factor);
        return Result.Success();
    }

    /// <summary>
    /// Issues the session of a completed sign-in with the multi-factor method. The session is bound to the stamp the
    /// sign-in stands on, and the authentication handler begins it only while the account in the database still has that
    /// very stamp, is active and has a password (<see cref="SignInRefusedException"/>, review R1-Z01).
    /// </summary>
    /// <param name="pending">The held sign-in, its pending step already ended (<see cref="EndPendingAsync"/>).</param>
    /// <param name="rememberMe">Whether the session outlives the browser.</param>
    /// <returns><see langword="false"/> when the sign-in was ended meanwhile: nothing was issued.</returns>
    public Task<bool> IssueAsync(PendingSecondFactor pending, bool rememberMe)
    {
        ArgumentNullException.ThrowIfNull(pending);
        return IssueSessionAsync(pending.User, pending.Stamp, rememberMe);
    }

    /// <summary>
    /// Completes a sign-in with a passkey whose answer was right: no pending step, since the device verified the person and
    /// the passkey replaces the password and the code. The use is written first, on the account and the passkey as they
    /// are: one the owner removed meanwhile, one removed by an administrator's reset or one whose counter did not grow
    /// (a copy, or a parallel request) opens nothing. The session is bound to the security stamp the passkey was checked
    /// under, like every sign-in (<see cref="IssueAsync"/>, review R1-Z01).
    /// </summary>
    /// <param name="user">The account the passkey belongs to.</param>
    /// <param name="used">The passkey as the answer left it.</param>
    /// <param name="rememberMe">Whether the session outlives the browser.</param>
    /// <returns>Whether the person is signed in.</returns>
    public async Task<bool> CompleteWithPasskeyAsync(User user, UserPasskeyInfo used, bool rememberMe)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(used);
        if (user.SecurityStamp is not { } stamp)
        {
            return false;
        }

        var name = string.Empty;
        var recorded = await saves.SaveAsync(
            user,
            async () =>
            {
                // An account without an authenticator has no passkey either (the reset removed them): fail closed.
                var passkey = await db.Passkeys.FirstOrDefaultAsync(p => p.UserId == user.Id && p.CredentialId == used.CredentialId, CancellationToken.None);
                if (passkey is null
                    || !user.TwoFactorEnabled
                    || !await StampStandsAsync(user, stamp)
                    || !passkey.RecordUse(used.SignCount, used.IsBackedUp, timeProvider.GetUtcNow()))
                {
                    return AccountSaves.Refused;
                }

                name = passkey.Name;
                return await userManager.UpdateAsync(user);
            },
            CancellationToken.None);
        if (!recorded.Succeeded || !await IssueSessionAsync(user, stamp, rememberMe))
        {
            return false;
        }

        await RecordSignInAsync(user, $"Ключ доступу «{name}»");
        return true;
    }

    /// <summary>
    /// Ends the pending sign-in of a request that holds it, redeeming its token (<see cref="TwoFactorRedemptions"/>):
    /// call it before anything the completed sign-in changes.
    /// </summary>
    /// <returns><see langword="false"/> when this request did not redeem the token (another request completed the same
    /// sign-in first, or the token expired): nothing of the sign-in may happen then.</returns>
    public async Task<bool> EndPendingAsync()
    {
        try
        {
            await signInManager.Context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
            return true;
        }
        catch (PendingSignInTakenException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether this pending sign-in may not connect an authenticator yet: an administrator reset the former one, so the
    /// password alone proves too little (audit AUTH-02: whoever knew it connected their own), and the code e-mailed to the
    /// account's present address was not entered in this sign-in.
    /// </summary>
    /// <param name="user">The user who passed the password step.</param>
    /// <returns><see langword="true"/> while the code is needed.</returns>
    public async Task<bool> NeedsMailboxProofAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.AuthenticatorResetAt is null)
        {
            return false;
        }

        var pending = await signInManager.Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        return pending.Principal?.FindFirstValue(AppClaimTypes.MailboxProof) != SignInGuardStore.AddressKey(user.NormalizedEmail);
    }

    /// <summary>
    /// Records in the pending sign-in that the owner entered the code e-mailed to the account's address: only this browser,
    /// and only until the pending sign-in ends.
    /// </summary>
    /// <param name="user">The user who passed the password step.</param>
    /// <returns><see langword="false"/> without a pending sign-in.</returns>
    public async Task<bool> ProveMailboxAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return await CarryAsync(AppClaimTypes.MailboxProof, SignInGuardStore.AddressKey(user.NormalizedEmail));
    }

    /// <summary>
    /// Gets the authenticator key being enrolled in this pending sign-in, creating it the first time. The key lives only
    /// in the pending sign-in (encrypted) until its first code is entered: every password step starts with a new key, and
    /// nobody learns a key the account will use later.
    /// </summary>
    /// <returns>The key, or <see langword="null"/> without a pending sign-in.</returns>
    public async Task<string?> GetAuthenticatorDraftAsync()
    {
        var pending = await signInManager.Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (pending.Principal is not { } principal)
        {
            return null;
        }

        if (ReadDraft(principal) is { } existing)
        {
            return existing;
        }

        var key = userManager.GenerateNewAuthenticatorKey();
        return await CarryAsync(AppClaimTypes.AuthenticatorDraft, DraftProtector.Protect(key)) ? key : null;
    }

    /// <summary>
    /// Reads the authenticator key being enrolled in this pending sign-in, creating none.
    /// </summary>
    /// <returns>The key, or <see langword="null"/> when this pending sign-in has none (the setup page was not opened).</returns>
    public async Task<string?> ReadAuthenticatorDraftAsync()
        => (await signInManager.Context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme)).Principal is { } pending ? ReadDraft(pending) : null;

    /// <summary>
    /// Finds the time step the first code of a key being enrolled belongs to; nothing of the account is read or changed.
    /// </summary>
    /// <param name="key">The key (<see cref="ReadAuthenticatorDraftAsync"/>).</param>
    /// <param name="code">The typed code: its digits.</param>
    /// <returns>The step, or <see langword="null"/> when the code is wrong.</returns>
    public long? FindFirstStep(string key, string code) => NewAuthenticator.FindStep(key, code, timeProvider.GetUtcNow());

    /// <summary>
    /// Puts the enrolled key on the account with the step its first code used up; the caller's save writes both.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="key">The key its code was checked against.</param>
    /// <param name="step">The step of the code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task SetAuthenticatorAsync(User user, string key, long step, CancellationToken cancellationToken)
        => NewAuthenticator.SetAsync(userStore, user, key, step, cancellationToken);

    /// <summary>
    /// Records a completed sign-in of two steps (<see cref="RecordSignInAsync(User, string)"/>), naming the provider or the
    /// directory it began at: whoever reads the trail tells a password of the cabinet from one it never saw.
    /// </summary>
    /// <param name="pending">The sign-in, its session issued.</param>
    /// <param name="factor">What the second factor was (audit details).</param>
    /// <returns>A task that completes when recorded.</returns>
    public async Task RecordSignInAsync(PendingSecondFactor pending, string factor)
    {
        ArgumentNullException.ThrowIfNull(pending);
        await RecordSignInAsync(pending.User, $"{await DescribeFirstStepAsync(pending.Provider)} + {factor}");
    }

    /// <summary>
    /// Records a completed sign-in: the moment, the wrong second-factor codes forgotten (review I1: they would otherwise
    /// add up across sign-ins into a lockout) and this browser remembered as a known device of the account (review L2). A
    /// parallel attempt of a second factor (another pending sign-in of the account, a guesser who knows the password)
    /// changes the account's concurrency stamp between the check and this save; the record is then made again on the
    /// account as the database holds it (review R1-V04: the lost save stayed in the change tracker, so the audit entry's
    /// save failed too and the owner with a right code got 409). The sign-in is audited whatever the outcome. That the
    /// result of this save is not looked at is a decision (review R1-Y05): the record admits nobody — the codes were
    /// checked and the session is issued by a condition of its own on the account's row —, and a right code must not fail
    /// because the moment of the sign-in could not be written.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="method">How the user signed in (audit details).</param>
    /// <returns>A task that completes when recorded.</returns>
    public async Task RecordSignInAsync(User user, string method)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = timeProvider.GetUtcNow();

        // Not the request's token here or below: the session is issued, a cancelled request must not leave it unrecorded.
        await saves.SaveAsync(
            user,
            async () =>
            {
                if (user.AccessFailedCount != 0 && userStore is IUserLockoutStore<User> lockouts)
                {
                    await lockouts.ResetAccessFailedCountAsync(user, CancellationToken.None);
                }

                user.RecordSignIn(now);
                return await userManager.UpdateAsync(user);
            },
            CancellationToken.None);
        devices.Remember(user.Id);
        await audit.WriteAsync(AuditActions.SignIn, user.Id, user.FullName, method, CancellationToken.None);
    }

    /// <summary>
    /// Describes for the audit trail what the sign-in began with.
    /// </summary>
    /// <param name="loginProvider">The provider's name in the links of the accounts, or <see langword="null"/>.</param>
    /// <returns>The cabinet's password, or the provider and its kind; one deleted meanwhile by its identifier.</returns>
    private async Task<string> DescribeFirstStepAsync(string? loginProvider)
    {
        if (loginProvider is null)
        {
            return "Пароль";
        }

        // Not the request's token: the session is issued.
        var provider = Guid.TryParse(loginProvider, out var id)
            ? await db.Set<IdentityProvider>().AsNoTracking().Where(p => p.Id == id).Select(static p => new { p.Name, p.Kind }).FirstOrDefaultAsync(CancellationToken.None)
            : null;
        if (provider is null)
        {
            return $"Вхід через видаленого провайдера {loginProvider}";
        }

        var kind = provider.Kind switch
        {
            IdentityProviderKind.Directory => "каталог LDAP",
            IdentityProviderKind.Saml => "SAML 2.0",
            _ => "OpenID Connect",
        };
        return $"Вхід через «{provider.Name}» ({kind})";
    }

    /// <summary>
    /// Issues the pending sign-in again with one more value in its token.
    /// </summary>
    /// <param name="type">The claim type.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> without a pending sign-in.</returns>
    private async Task<bool> CarryAsync(string type, string value)
    {
        var context = signInManager.Context;
        var pending = await context.AuthenticateAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (pending.Principal is not { } principal)
        {
            return false;
        }

        var identity = new ClaimsIdentity(principal.Claims.Where(c => c.Type != type), principal.Identity?.AuthenticationType);
        identity.AddClaim(new Claim(type, value));
        await context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, new ClaimsPrincipal(identity), pending.Properties);
        return true;
    }

    /// <summary>
    /// Whether a sign-in bound to a security stamp still stands on the account as the request knows it now.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="stamp">The stamp the sign-in is bound to.</param>
    /// <returns><see langword="true"/> while it stands.</returns>
    private async Task<bool> StampStandsAsync(User user, string stamp)
        => user.SecurityStamp == stamp && await signInManager.CanSignInAsync(user);

    /// <summary>
    /// Issues the session of a completed sign-in with the multi-factor method.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="stamp">The stamp the sign-in is bound to.</param>
    /// <param name="rememberMe">Whether the session outlives the browser.</param>
    /// <returns><see langword="false"/> when the sign-in was ended meanwhile: nothing was issued.</returns>
    private async Task<bool> IssueSessionAsync(User user, string stamp, bool rememberMe)
    {
        if (!await StampStandsAsync(user, stamp))
        {
            return false;
        }

        try
        {
            var properties = new AuthenticationProperties { IsPersistent = rememberMe };
            properties.SetParameter<DateTimeOffset?>(JwtAuthenticationHandler.DeviceSinceParameter, devices.SinceOf(user.Id));
            await signInManager.SignInWithClaimsAsync(user, properties, [new Claim(AppClaimTypes.AuthenticationMethod, "mfa")]);
            return true;
        }
        catch (SignInRefusedException)
        {
            return false;
        }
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
