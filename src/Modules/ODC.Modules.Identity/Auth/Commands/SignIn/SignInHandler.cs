using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignIn;

/// <summary>
/// Verifies the password. Every attempt is reserved before its password is hashed (review R1-T01). On a browser that
/// signed in to the account before (<see cref="KnownDevices"/>) it is reserved by that device alone, in the shared guard
/// (<see cref="SignInGuardStore"/>): the owner's own browser is judged by its own allowance, never by the pause of the
/// anonymous source (review R1-Q03). Elsewhere — and on a known device that used up its allowance, which counts as
/// unknown until a sign-in completes on it again (review R1-Q02) — it is reserved first by its source
/// (<see cref="SignInThrottle"/>: typed address and client, a growing wait), then by the address in the shared guard.
/// Guessing from everywhere locks the address for unknown devices only, so nobody can lock the owner out of their own
/// browser (review L2). The right password takes the reservations back; a refused attempt answers like a wrong password.
/// Only so many attempts at once hash a password (<see cref="PasswordLane"/>), a part of them kept for the known devices, so
/// a flood of strangers keeps no owner waiting (review R1-C06); one that gets no turn is not counted.
/// <para>
/// An address of a directory's domain is judged by the same rules, but its password is the directory's
/// (<see cref="DirectorySignIn"/>) and never the cabinet's instead, with turns of its own and a stricter limit of the address.
/// </para>
/// </summary>
/// <param name="signInManager">The sign-in manager.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="lane">The passwords hashed at once.</param>
/// <param name="throttle">The wrong passwords of the sources.</param>
/// <param name="guards">The wrong passwords of the addresses and known devices.</param>
/// <param name="devices">The browsers that signed in successfully.</param>
/// <param name="options">The limits.</param>
/// <param name="currentUser">The request (the client's address).</param>
/// <param name="directoryAccounts">Whose password is a directory's.</param>
/// <param name="directories">Asks the directories.</param>
/// <param name="links">Links the account with the person of the directory.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignInHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    IAuditLogger audit,
    PasswordLane lane,
    SignInThrottle throttle,
    SignInGuardStore guards,
    KnownDevices devices,
    IOptions<SignInThrottleOptions> options,
    ICurrentUser currentUser,
    DirectoryAccounts directoryAccounts,
    DirectorySignIn directories,
    SsoAccounts links,
    TimeProvider timeProvider) : IRequestHandler<SignInCommand, Result<LoginResponseDto>>
{
    /// <summary>
    /// The audit details of an attempt refused by the lock for unknown devices.
    /// </summary>
    private const string LockedDetails = "Спроба входу під час блокування";

    /// <inheritdoc />
    public async Task<Result<LoginResponseDto>> HandleAsync(SignInCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var email = request.Email?.Trim() ?? string.Empty;

        // Keyed exactly as Identity finds the account (review R1-T03), whether or not it exists, so the wait reveals
        // nothing and every spelling of one address counts together.
        var normalized = userManager.NormalizeEmail(email) ?? string.Empty;
        var user = email.Length == 0 ? null : await userManager.FindByEmailAsync(email);
        var started = timeProvider.GetTimestamp();
        if (await directoryAccounts.FindAsync(user?.Email ?? email, cancellationToken) is not { } provider)
        {
            return await CountAsync(request, user, normalized, (lane, options.Value.AddressLimits), CheckAsync, cancellationToken);
        }

        var result = await CountAsync(request, user, normalized, (directories.Turns, directories.AddressLimits), attempt => AskAsync(provider, attempt), cancellationToken);
        if (!result.IsSuccess)
        {
            await directories.PadAsync(started, cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Takes a turn, counts the attempt and only then decides it.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="user">The account of the address, or <see langword="null"/>.</param>
    /// <param name="normalized">The normalized typed address.</param>
    /// <param name="rules">Whose turns it takes and the limits of the address.</param>
    /// <param name="decide">Decides the attempt.</param>
    /// <param name="cancellationToken">The cancellation token, until the attempt is counted.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> CountAsync(
        SignInCommand request,
        User? user,
        string normalized,
        (PasswordLane Turns, SignInGuardLimits Limits) rules,
        Func<PasswordAttempt, Task<Result<LoginResponseDto>>> decide,
        CancellationToken cancellationToken)
    {
        var addressKey = SignInGuardStore.AddressKey(normalized);
        var (entered, reservation) = await EnterAsync(rules.Turns, user is null ? null : devices.Find(user.Id), cancellationToken);
        using var turn = entered;
        if (turn is null)
        {
            return PasswordLane.Busy();
        }

        if (reservation is null)
        {
            if (!throttle.TryReserve(addressKey, currentUser.IpAddress, out var wait))
            {
                return SignInThrottle.Delayed(wait);
            }

            // An unknown account is reserved by its address too: the answers must not tell them apart.
            reservation = await guards.ReserveAsync(addressKey, rules.Limits, CancellationToken.None);
        }

        // From here on the attempt is counted, so nothing takes the request's token: whoever closed the connection at once
        // guessed without a trace in the audit trail (review R1-C01).
        return await decide(new PasswordAttempt(request, user, normalized, reservation));
    }

    /// <summary>
    /// Checks the cabinet's own password.
    /// </summary>
    /// <param name="attempt">The counted attempt.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> CheckAsync(PasswordAttempt attempt)
    {
        var (user, normalized, password, reservation) = (attempt.User, attempt.Normalized, attempt.Password, attempt.Reservation);
        if (!reservation.Allowed)
        {
            // The same answer and the same work as a wrong password: the lock tells a guesser nothing.
            _ = userManager.PasswordHasher.HashPassword(user ?? new User("timing@odc.local", "-", "-", null), password);
            await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails);
            return Error.Validation(SignInFlow.GenericError);
        }

        if (user is null)
        {
            // Spend comparable time to avoid revealing which e-mails exist.
            _ = userManager.PasswordHasher.HashPassword(new User("timing@odc.local", "-", "-", null), password);
            await AuditFailureAsync(null, normalized, AuditActions.SignInFailed, "Невідомий обліковий запис");
            return Error.Validation(SignInFlow.GenericError);
        }

        if (user.AwaitsActivation)
        {
            // No password to check: Identity would answer at once, which tells such accounts apart; hash anyway.
            _ = userManager.PasswordHasher.HashPassword(user, password);
        }

        Microsoft.AspNetCore.Identity.SignInResult result;
        try
        {
            result = await signInManager.PasswordSignInAsync(user, password, attempt.RememberMe, lockoutOnFailure: false);
        }
        catch (SigningKeyUnavailableException)
        {
            // Only a right password comes as far as the token of the second step, and the key made no signature for it
            // (review R1-D02): the attempt is no failure of the person, who is asked to try again, so it is taken back
            // like any right one. A wrong password never reaches the key and stays counted.
            await ReleaseAsync(attempt);
            throw;
        }

        if (result.RequiresTwoFactor || result.Succeeded)
        {
            await ReleaseAsync(attempt);
            return SignInFlow.NextStep(user);
        }

        if (result.IsLockedOut)
        {
            // Wrong second-factor codes locked the account (Identity reports it before checking the password): answering
            // differently would reveal the account and let a locked-out attacker keep testing passwords. Hash anyway so
            // the timing matches; the attempt stays counted. A decision, not an oversight (review R1-Q05): the password is
            // never compared while the second factor is locked, so even the owner's right password is counted here like a
            // wrong one and not taken back — taking it back would need the comparison that must not happen. The owner
            // loses at most a few of the allowance of their device or source; an administrator's unlock or password
            // reset forgets the lock of the address too.
            _ = userManager.PasswordHasher.HashPassword(user, password);
            await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails);
            return Error.Validation(SignInFlow.GenericError);
        }

        if (result.IsNotAllowed)
        {
            // A blocked account (or one that awaits its activation, which no password opens): say so only to someone who knows the password, and never while it is locked out (no
            // oracle); wrong guesses count like the others.
            if (await userManager.IsLockedOutAsync(user))
            {
                _ = userManager.PasswordHasher.HashPassword(user, password);
                await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails);
                return Error.Validation(SignInFlow.GenericError);
            }

            if (await userManager.CheckPasswordAsync(user, password))
            {
                await ReleaseAsync(attempt);
                await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Обліковий запис заблоковано", CancellationToken.None);
                return Error.Validation(Texts.T("Обліковий запис заблоковано. Зверніться до адміністратора."));
            }

            await CountWrongPasswordAsync(user, reservation, user.IsActive ? "Вхід до облікового запису, що чекає активації" : "Неправильний пароль (заблокований обліковий запис)");
            return Error.Validation(SignInFlow.GenericError);
        }

        await CountWrongPasswordAsync(user, reservation, "Неправильний пароль");
        return Error.Validation(SignInFlow.GenericError);
    }

    /// <summary>
    /// Asks the directory of the address's domain. An account a directory never signs in keeps the cabinet's password, which is
    /// never sent there. Every other attempt does the same work there and is refused alike; the reason is in the audit trail.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="attempt">The counted attempt.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> AskAsync(IdentityProvider provider, PasswordAttempt attempt)
    {
        var (user, address) = (attempt.User, attempt.Address);
        string? refusal = null;
        var isUndecided = false;
        try
        {
            if (user is not null && await directoryAccounts.KeepsOwnPasswordAsync(provider, user, CancellationToken.None))
            {
                return await CheckOwnAsync(provider, attempt);
            }
        }
        catch (OrganizationUnavailableException)
        {
            // Whether the person administers the platform is not known, so their password goes nowhere.
            refusal = "організація облікового запису не відповідає";
            isUndecided = true;
        }

        var isLocked = !attempt.Reservation.Allowed || (user is not null && await userManager.IsLockedOutAsync(user));
        if (user is { IsActive: false })
        {
            refusal ??= "обліковий запис заблоковано";
        }

        var check = await directories.CheckAsync(provider, isLocked || refusal is not null ? null : user, address, attempt.Password, CancellationToken.None);
        if (check.Status == LdapStatus.Unavailable)
        {
            return await FailAsync(provider, attempt, isCounted: check.ReachedBind && !isUndecided);
        }

        if (isUndecided)
        {
            // The typed password was compared with nothing, so it is no wrong one (review R1-E02): else the owner's own tries
            // locked the address long after the organization was back. The answer stays the same, and so does the pause of the source.
            await guards.ReleaseAsync(attempt.Reservation, CancellationToken.None);
        }

        if (isLocked || user is null)
        {
            await AuditFailureAsync(user, attempt.Normalized, isLocked ? AuditActions.LockedOut : AuditActions.SignInFailed, isLocked ? LockedDetails : "Невідомий обліковий запис");
            return Error.Validation(SignInFlow.GenericError);
        }

        if (check is not { Status: LdapStatus.Done, Subject: { } subject })
        {
            var reservation = isUndecided ? attempt.Reservation with { Locks = false } : attempt.Reservation;
            await CountWrongPasswordAsync(user, reservation, $"Вхід через «{provider.Name}»: {refusal ?? check.Reason}");
            return Error.Validation(SignInFlow.GenericError);
        }

        await ReleaseAsync(attempt);
        return await OpenAsync(provider, user, new SsoIdentity(subject, user.Email ?? address), attempt.RememberMe);
    }

    /// <summary>
    /// Checks the cabinet's password of an account of a directory's domain. A wrong one is followed by the work of every other
    /// attempt there, with a random password: else a directory that is down would tell such accounts from the others.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="attempt">The counted attempt.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> CheckOwnAsync(IdentityProvider provider, PasswordAttempt attempt)
    {
        Result<LoginResponseDto> result;
        using (var hashing = await lane.EnterAsync(CancellationToken.None))
        {
            if (hashing is null)
            {
                await ReleaseAsync(attempt);
                return PasswordLane.Busy();
            }

            result = await CheckAsync(attempt);
        }

        if (result.IsSuccess)
        {
            return result;
        }

        var check = await directories.CheckAsync(provider, null, attempt.Address, string.Empty, CancellationToken.None);
        return check.Status == LdapStatus.Unavailable ? DirectorySignIn.Unavailable() : result;
    }

    /// <summary>
    /// Answers while the directory cannot be asked. An attempt that never came to a password, or whose password had to stay
    /// here, is not the person's failure; the pause of the source stays, so nobody hammers a directory that struggles.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="attempt">The counted attempt.</param>
    /// <param name="isCounted">Whether the attempt stays counted.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> FailAsync(IdentityProvider provider, PasswordAttempt attempt, bool isCounted)
    {
        if (!isCounted)
        {
            await guards.ReleaseAsync(attempt.Reservation, CancellationToken.None);
        }

        await AuditFailureAsync(attempt.User, attempt.Normalized, AuditActions.SignInFailed, $"Вхід через «{provider.Name}»: каталог не відповідає");
        return DirectorySignIn.Unavailable();
    }

    /// <summary>
    /// Opens the pending sign-in of a person whose directory's password was right: the account is linked the first time by the
    /// rules of every provider (<see cref="SsoAccounts"/>), and the cabinet's second factor follows.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="user">The account whose password was checked.</param>
    /// <param name="identity">The proved person.</param>
    /// <param name="rememberMe">Whether the session outlives the browser.</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> OpenAsync(IdentityProvider provider, User user, SsoIdentity identity, bool rememberMe)
    {
        var outcome = await links.FindAsync(provider, identity, CancellationToken.None);
        if (outcome.User is not { } found)
        {
            // Refused and audited there; "not now" is the only other thing it says.
            return outcome.Refusal == SsoRefusal.Unavailable ? PasswordLane.Busy() : Error.Validation(SignInFlow.GenericError);
        }

        var isSame = found.Id == user.Id;
        if (isSame && (await signInManager.ExternalLoginSignInAsync(provider.LoginProvider, identity.Subject, rememberMe, bypassTwoFactor: false)).RequiresTwoFactor)
        {
            return SignInFlow.NextStep(found);
        }

        var reason = isSame ? "обліковий запис щойно змінено або заблоковано" : "людину каталогу пов'язано з іншим обліковим записом";
        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, $"Вхід через «{provider.Name}»: {reason}", CancellationToken.None);
        return Error.Validation(SignInFlow.GenericError);
    }

    /// <summary>
    /// Takes a turn of the hashing: a browser known to the account one of those kept for such browsers, with the attempt
    /// reserved by that device while it has allowance left; any other, and a device that used its allowance up, one of
    /// everybody's.
    /// </summary>
    /// <param name="turns">The turns: the cabinet's or the directories'.</param>
    /// <param name="nonce">What the browser holds for the account, or <see langword="null"/> when it is unknown.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The turn, or <see langword="null"/> when none came free in time, and the device's reservation, or
    /// <see langword="null"/> when the browser counts as unknown.</returns>
    private async Task<(IDisposable? Turn, SignInGuardReservation? Device)> EnterAsync(PasswordLane turns, string? nonce, CancellationToken cancellationToken)
    {
        if (nonce is not null)
        {
            var own = await turns.EnterKnownAsync(cancellationToken);
            if (own is null)
            {
                return (null, null);
            }

            SignInGuardReservation device;
            try
            {
                device = await guards.ReserveAsync(SignInGuardStore.DeviceKey(nonce), options.Value.DeviceLimits, CancellationToken.None);
            }
            catch
            {
                own.Dispose();
                throw;
            }

            if (device.Allowed)
            {
                return (own, device);
            }

            own.Dispose();
        }

        return (await turns.EnterAsync(cancellationToken), null);
    }

    /// <summary>
    /// Takes the reservations of an attempt with the right password back.
    /// </summary>
    /// <param name="attempt">The attempt.</param>
    /// <returns>A task.</returns>
    private async Task ReleaseAsync(PasswordAttempt attempt)
    {
        throttle.Release(SignInGuardStore.AddressKey(attempt.Normalized), currentUser.IpAddress);

        // Not the request's token: the password was right, a cancelled request must not leave a failure behind.
        await guards.ReleaseAsync(attempt.Reservation, CancellationToken.None);
    }

    /// <summary>
    /// Audits a wrong password and, when it started a lock, the lock.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="reservation">The guard's reservation of the attempt.</param>
    /// <param name="details">The audit details.</param>
    /// <returns>A task.</returns>
    private async Task CountWrongPasswordAsync(User user, SignInGuardReservation reservation, string details)
    {
        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, details, CancellationToken.None);
        if (reservation.Locks)
        {
            var reason = reservation.Key == SignInGuardStore.DeviceKey(devices.Find(user.Id) ?? string.Empty)
                ? "Пристрій більше не вважається знайомим до наступного входу: забагато неправильних паролів"
                : "Заблоковано для нових пристроїв: забагато неправильних паролів з різних адрес";
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, reason, CancellationToken.None);
        }
    }

    /// <summary>
    /// Audits a refused or failed attempt; an unknown address is named by a short hash, never by the typed text (it is
    /// sometimes a password typed into the wrong field), which still tells repeated attempts at one address apart.
    /// </summary>
    /// <param name="user">The account, when the address has one.</param>
    /// <param name="normalized">The normalized typed address.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="details">The audit details.</param>
    /// <returns>A task.</returns>
    private Task AuditFailureAsync(User? user, string normalized, string action, string details)
        => user is null
            ? audit.WriteAsync(AuditActions.SignInFailed, null, "sha256:" + AccountActivationService.HashEmail(normalized)[..16], action == AuditActions.LockedOut ? "Невідомий обліковий запис (блокування)" : details, CancellationToken.None)
            : audit.WriteAsync(action, user.Id, user.FullName, details, CancellationToken.None);
}
