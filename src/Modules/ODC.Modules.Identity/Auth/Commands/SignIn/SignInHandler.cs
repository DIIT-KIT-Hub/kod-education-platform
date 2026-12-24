using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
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
internal sealed class SignInHandler(
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    IAuditLogger audit,
    PasswordLane lane,
    SignInThrottle throttle,
    SignInGuardStore guards,
    KnownDevices devices,
    IOptions<SignInThrottleOptions> options,
    ICurrentUser currentUser) : IRequestHandler<SignInCommand, Result<LoginResponseDto>>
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
        var password = request.Password ?? string.Empty;
        var source = currentUser.IpAddress;

        // Keyed exactly as Identity finds the account (review R1-T03), whether or not it exists, so the wait reveals
        // nothing and every spelling of one address counts together.
        var normalized = userManager.NormalizeEmail(email) ?? string.Empty;
        var addressKey = SignInGuardStore.AddressKey(normalized);
        var user = email.Length == 0 ? null : await userManager.FindByEmailAsync(email);
        var (entered, reservation) = await EnterAsync(user is null ? null : devices.Find(user.Id), cancellationToken);
        using var turn = entered;
        if (turn is null)
        {
            return PasswordLane.Busy();
        }

        if (reservation is null)
        {
            if (!throttle.TryReserve(addressKey, source, out var wait))
            {
                return SignInThrottle.Delayed(wait);
            }

            // An unknown account is reserved by its address too: the answers must not tell them apart.
            reservation = await guards.ReserveAsync(addressKey, options.Value.AddressLimits, cancellationToken);
        }

        if (!reservation.Allowed)
        {
            // The same answer and the same work as a wrong password: the lock tells a guesser nothing.
            _ = userManager.PasswordHasher.HashPassword(user ?? new User("timing@odc.local", "-", "-", null), password);
            await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails, cancellationToken);
            return Error.Validation(SignInFlow.GenericError);
        }

        if (user is null)
        {
            // Spend comparable time to avoid revealing which e-mails exist.
            _ = userManager.PasswordHasher.HashPassword(new User("timing@odc.local", "-", "-", null), password);
            await AuditFailureAsync(null, normalized, AuditActions.SignInFailed, "Невідомий обліковий запис", cancellationToken);
            return Error.Validation(SignInFlow.GenericError);
        }

        if (user.AwaitsActivation)
        {
            // No password to check: Identity would answer at once, which tells such accounts apart; hash anyway.
            _ = userManager.PasswordHasher.HashPassword(user, password);
        }

        var result = await signInManager.PasswordSignInAsync(user, password, request.RememberMe, lockoutOnFailure: false);
        if (result.RequiresTwoFactor || result.Succeeded)
        {
            await ReleaseAsync(reservation, addressKey, source);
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
            await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails, cancellationToken);
            return Error.Validation(SignInFlow.GenericError);
        }

        if (result.IsNotAllowed)
        {
            // A blocked account (or one that awaits its activation, which no password opens): say so only to someone who knows the password, and never while it is locked out (no
            // oracle); wrong guesses count like the others.
            if (await userManager.IsLockedOutAsync(user))
            {
                _ = userManager.PasswordHasher.HashPassword(user, password);
                await AuditFailureAsync(user, normalized, AuditActions.LockedOut, LockedDetails, cancellationToken);
                return Error.Validation(SignInFlow.GenericError);
            }

            if (await userManager.CheckPasswordAsync(user, password))
            {
                await ReleaseAsync(reservation, addressKey, source);
                await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Обліковий запис заблоковано", cancellationToken);
                return Error.Validation(Texts.T("Обліковий запис заблоковано. Зверніться до адміністратора."));
            }

            await CountWrongPasswordAsync(user, reservation, user.IsActive ? "Вхід до облікового запису, що чекає активації" : "Неправильний пароль (заблокований обліковий запис)", cancellationToken);
            return Error.Validation(SignInFlow.GenericError);
        }

        await CountWrongPasswordAsync(user, reservation, "Неправильний пароль", cancellationToken);
        return Error.Validation(SignInFlow.GenericError);
    }

    /// <summary>
    /// Takes a turn of the hashing: a browser known to the account one of those kept for such browsers, with the attempt
    /// reserved by that device while it has allowance left; any other, and a device that used its allowance up, one of
    /// everybody's.
    /// </summary>
    /// <param name="nonce">What the browser holds for the account, or <see langword="null"/> when it is unknown.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The turn, or <see langword="null"/> when none came free in time, and the device's reservation, or
    /// <see langword="null"/> when the browser counts as unknown.</returns>
    private async Task<(IDisposable? Turn, SignInGuardReservation? Device)> EnterAsync(string? nonce, CancellationToken cancellationToken)
    {
        if (nonce is not null)
        {
            var own = await lane.EnterKnownAsync(cancellationToken);
            if (own is null)
            {
                return (null, null);
            }

            SignInGuardReservation device;
            try
            {
                device = await guards.ReserveAsync(SignInGuardStore.DeviceKey(nonce), options.Value.DeviceLimits, cancellationToken);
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

        return (await lane.EnterAsync(cancellationToken), null);
    }

    /// <summary>
    /// Takes the reservations of an attempt with the right password back.
    /// </summary>
    /// <param name="reservation">The guard's reservation.</param>
    /// <param name="addressKey">The key of the typed address.</param>
    /// <param name="source">The client's address.</param>
    /// <returns>A task.</returns>
    private async Task ReleaseAsync(SignInGuardReservation reservation, string addressKey, string? source)
    {
        throttle.Release(addressKey, source);

        // Not the request's token: the password was right, a cancelled request must not leave a failure behind.
        await guards.ReleaseAsync(reservation, CancellationToken.None);
    }

    /// <summary>
    /// Audits a wrong password and, when it started a lock, the lock.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="reservation">The guard's reservation of the attempt.</param>
    /// <param name="details">The audit details.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CountWrongPasswordAsync(User user, SignInGuardReservation reservation, string details, CancellationToken cancellationToken)
    {
        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, details, cancellationToken);
        if (reservation.Locks)
        {
            var reason = reservation.Key == SignInGuardStore.DeviceKey(devices.Find(user.Id) ?? string.Empty)
                ? "Пристрій більше не вважається знайомим до наступного входу: забагато неправильних паролів"
                : "Заблоковано для нових пристроїв: забагато неправильних паролів з різних адрес";
            await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, reason, cancellationToken);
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
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private Task AuditFailureAsync(User? user, string normalized, string action, string details, CancellationToken cancellationToken)
        => user is null
            ? audit.WriteAsync(AuditActions.SignInFailed, null, "sha256:" + AccountActivationService.HashEmail(normalized)[..16], action == AuditActions.LockedOut ? "Невідомий обліковий запис (блокування)" : details, cancellationToken)
            : audit.WriteAsync(action, user.Id, user.FullName, details, cancellationToken);
}
