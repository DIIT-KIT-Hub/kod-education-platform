using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Commands.ConfirmEmail;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;

/// <summary>
/// Checks the e-mailed code and records the proof in the pending sign-in of this very browser
/// (<see cref="SignInFlow.ProveMailboxAsync"/>); nothing of the account changes. Every code is counted before it is compared
/// by a guard of its own, with the limits of the confirmation of an address, never by the lockout of the second factor:
/// wrong codes here must not keep the owner from signing in once the authenticator is connected.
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
            return Error.Validation(Texts.T("Код застарів або надісланий на іншу адресу. Надішліть новий код."), ConfirmEmailHandler.ConfirmationInvalidCode);
        }

        var reservation = await guards.ReserveAsync(SignInGuardStore.AuthenticatorCodeKey(user.Id), ConfirmEmailHandler.Limits, cancellationToken);
        if (!reservation.Allowed)
        {
            return new Error(ConfirmEmailHandler.TooManyAttemptsCode, Texts.T("Забагато неправильних кодів. Спробуйте пізніше."), ErrorType.TooManyRequests)
            {
                RetryAfter = reservation.LockedUntil - timeProvider.GetUtcNow(),
            };
        }

        if (!EmailConfirmations.Matches(confirmation, request.Code, timeProvider.GetUtcNow()))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код із листа (підключення автентифікатора)", cancellationToken);
            if (reservation.Locks)
            {
                await audit.WriteAsync(AuditActions.LockedOut, user.Id, user.FullName, $"Код із листа для підключення автентифікатора. Неправильних кодів поспіль: {reservation.Failures}, до {reservation.LockedUntil:O}", cancellationToken);
            }

            return Error.Validation(Texts.T("Код неправильний. Перевірте лист і введіть код ще раз."), ConfirmEmailHandler.CodeInvalidCode);
        }

        // Not the request's token: the code was right, a cancelled request must not leave a failure behind.
        await guards.ReleaseAsync(reservation, CancellationToken.None);
        return await flow.ProveMailboxAsync(user) ? Result.Success() : SignInFlow.NoPendingSignIn();
    }
}
