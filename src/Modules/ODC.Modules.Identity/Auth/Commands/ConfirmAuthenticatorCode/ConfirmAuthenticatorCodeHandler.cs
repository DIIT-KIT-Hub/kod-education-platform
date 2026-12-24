using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;

/// <summary>
/// Checks the e-mailed code and records the proof in the pending sign-in of this very browser
/// (<see cref="SignInFlow.ProveMailboxAsync"/>); nothing of the account changes. Every code is counted before it is compared
/// by a guard of its own, with the limits of the confirmation of an address, never by the lockout of the second factor:
/// wrong codes here must not keep the owner from signing in once the authenticator is connected. The guard counts by the
/// network, with a ceiling of the account (review SF-4), so whoever knows the password does not use up the owner's attempts.
/// </summary>
/// <param name="flow">The pending sign-in.</param>
/// <param name="confirmations">Reads the token.</param>
/// <param name="guards">Counts the codes checked.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ConfirmAuthenticatorCodeHandler(
    SignInFlow flow,
    EmailConfirmations confirmations,
    SignInGuardStore guards,
    TimeProvider timeProvider,
    IAuditLogger audit) : IRequestHandler<ConfirmAuthenticatorCodeCommand, Result>
{
    /// <summary>
    /// The ceiling of the wrong codes of an account over every network: the codes stay far from guessable.
    /// </summary>
    public static readonly SignInGuardLimits Ceiling = new(20, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmAuthenticatorCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: false } user)
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (!await flow.NeedsMailboxProofAsync(user))
        {
            return Result.Success();
        }

        var confirmation = confirmations.Read(request.Token, EmailConfirmations.AuthenticatorPurpose);
        if (confirmation is null || confirmation.UserId != user.Id || !string.Equals(confirmation.Email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            return EmailCodeRefusal.Stale();
        }

        // Counted, compared and audited whether or not the client still waits (review R1-C01).
        cancellationToken.ThrowIfCancellationRequested();
        var reservation = await guards.ReserveBothAsync(
            SignInGuardStore.AuthenticatorCodeKey(user.Id, flow.Source),
            EmailCodeRefusal.Limits,
            SignInGuardStore.AuthenticatorCodeKey(user.Id, source: null),
            Ceiling,
            CancellationToken.None);
        if (!reservation.Allowed)
        {
            return EmailCodeRefusal.TooManyAttempts(reservation.Deciding.LockedUntil - timeProvider.GetUtcNow());
        }

        if (!EmailConfirmations.Matches(confirmation, request.Code, timeProvider.GetUtcNow()))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код із листа (підключення автентифікатора)", cancellationToken);
            if (reservation.Locks)
            {
                await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, $"Код із листа для підключення автентифікатора. Неправильних кодів поспіль: {reservation.Deciding.Failures}, до {reservation.Deciding.LockedUntil:O}", cancellationToken);
            }

            return EmailCodeRefusal.Wrong();
        }

        // Not the request's token: the code was right, a cancelled request must not leave a failure behind.
        await guards.ReleaseAsync(reservation, CancellationToken.None);
        return await flow.ProveMailboxAsync(user) ? Result.Success() : SignInFlow.NoPendingSignIn();
    }
}
