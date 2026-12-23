using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// E-mails a six-digit code to the account's address when nobody proved it yet (a new address of the profile or of an
/// administrator, review R1-X01): the e-mail names nobody, and the token it answers carries the code for the check
/// (<see cref="EmailConfirmations"/>; with the token of the code the browser held, the new token accepts that code too:
/// review R1-Y03). Stored in the e-mail outbox before this answers. One person asks at most
/// <c>RateLimits:EmailConfirmations</c> codes an hour (the endpoint's rate limit).
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="confirmations">Issues the codes.</param>
/// <param name="outbox">Stores the e-mail.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SendEmailConfirmationHandler(
    ProfileAccount account,
    EmailConfirmations confirmations,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    IAuditLogger audit) : IRequestHandler<SendEmailConfirmationCommand, Result<EmailConfirmationDto>>
{
    /// <summary>
    /// The error code of an address that is confirmed already.
    /// </summary>
    public const string AlreadyConfirmedCode = "email_already_confirmed";

    /// <inheritdoc />
    public async Task<Result<EmailConfirmationDto>> HandleAsync(SendEmailConfirmationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user?.Email is not { Length: > 0 } email)
        {
            return Error.Unauthorized();
        }

        if (user.EmailConfirmed)
        {
            return Error.Conflict(Texts.T("Адресу електронної пошти вже підтверджено."), AlreadyConfirmedCode);
        }

        if (!outbox.IsEnabled)
        {
            return new Error(EmailOptions.UnavailableCode, Texts.T("Надсилання листів не налаштовано, тому підтвердити адресу зараз неможливо. Зверніться до адміністратора."), ErrorType.Unavailable);
        }

        var (token, confirmation) = confirmations.Issue(user.Id, email, request.PreviousToken);
        await outbox.SendAsync([AccountEmails.EmailConfirmationCode(user, confirmation.Code, EmailConfirmations.Lifetime, emailOptions.Value.SiteUrl)], cancellationToken);
        await audit.WriteAsync(AuditActions.EmailConfirmationSent, user.Id, user.FullName, email, cancellationToken);
        return new EmailConfirmationDto(token, confirmation.IssuedAt + EmailConfirmations.Lifetime);
    }
}
