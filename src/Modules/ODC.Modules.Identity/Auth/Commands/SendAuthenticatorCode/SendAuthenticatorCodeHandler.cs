using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;

/// <summary>
/// E-mails a six-digit code to the address the account has now: the same codes and tokens as the confirmation of an address
/// (<see cref="EmailConfirmations"/>), of a purpose of their own. An address the owner never proved gets it as well, naming
/// nobody: the password is still needed besides, so a stranger's mailbox opens nothing, and an administrator who corrects the
/// address moves the code with it. At most <see cref="MailLimits"/> an hour from one network and <see cref="MailCeiling"/>
/// of the account (review SF-4: whoever knew the password used up the owner's e-mails too), counted before the code is made,
/// whoever passed the password step: the answers tell nothing the password step did not.
/// </summary>
/// <param name="flow">The pending sign-in.</param>
/// <param name="confirmations">Issues the code.</param>
/// <param name="guards">Counts the e-mails.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="outbox">The e-mail outbox.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SendAuthenticatorCodeHandler(
    SignInFlow flow,
    EmailConfirmations confirmations,
    SignInGuardStore guards,
    TimeProvider timeProvider,
    IEmailOutbox outbox,
    IAuditLogger audit) : IRequestHandler<SendAuthenticatorCodeCommand, Result<AuthenticatorCodeSentDto>>
{
    /// <summary>
    /// The budget of one network: five e-mails an hour, then one an hour while they go on.
    /// </summary>
    public static readonly SignInGuardLimits MailLimits = new(5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <summary>
    /// The ceiling of an account over every network, as of the codes of an activation: a mailbox is never flooded.
    /// </summary>
    public static readonly SignInGuardLimits MailCeiling = new(20, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <inheritdoc />
    public async Task<Result<AuthenticatorCodeSentDto>> HandleAsync(SendAuthenticatorCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await flow.GetPendingUserAsync() is not { TwoFactorEnabled: false, Email: { Length: > 0 } email } user || !await flow.NeedsMailboxProofAsync(user))
        {
            return SignInFlow.NoPendingSignIn();
        }

        if (!outbox.IsEnabled)
        {
            return new Error(EmailOptions.UnavailableCode, Texts.T("Надсилання листів не налаштовано, тому підключити новий автентифікатор зараз неможливо. Зверніться до адміністратора."), ErrorType.Unavailable);
        }

        var reservation = await guards.ReserveBothAsync(
            SignInGuardStore.AuthenticatorCodeMailKey(user.Id, flow.Source),
            MailLimits,
            SignInGuardStore.AuthenticatorCodeMailKey(user.Id, source: null),
            MailCeiling,
            cancellationToken);
        if (!reservation.Allowed)
        {
            return new Error(SignInFlow.TooManyCodesCode, Texts.T("Забагато запитів на код. Спробуйте пізніше."), ErrorType.TooManyRequests)
            {
                RetryAfter = reservation.Deciding.LockedUntil - timeProvider.GetUtcNow(),
            };
        }

        var (token, confirmation) = confirmations.Issue(user.Id, email, request.PreviousToken, EmailConfirmations.AuthenticatorPurpose);
        outbox.Enqueue(AccountSecurityEmails.AuthenticatorSetupCode(user, confirmation.Code, EmailConfirmations.Lifetime));

        // One save writes both.
        await audit.WriteAsync(AuditActions.AuthenticatorCodeSent, user.Id, user.FullName, null, cancellationToken);
        return new AuthenticatorCodeSentDto(token, confirmation.IssuedAt + EmailConfirmations.Lifetime);
    }
}
