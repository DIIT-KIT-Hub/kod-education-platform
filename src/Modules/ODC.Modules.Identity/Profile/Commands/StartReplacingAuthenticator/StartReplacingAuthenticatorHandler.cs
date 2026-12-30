using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;

/// <summary>
/// Checks the former second factor — a code of the authenticator or, when the phone is lost, a recovery code, both used up
/// and both counted toward the lockout before they are checked — and makes the key of the new one. Nothing of the account
/// changes until the new application shows its first code. A passkey is no proof here: the two ways in stay independent, so
/// neither alone takes the other one over.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="drafts">Makes the token of the new key.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice of a used recovery code.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="fresh">Keeps a sign-in on a new device from ending those of earlier ones.</param>
internal sealed class StartReplacingAuthenticatorHandler(
    ProfileAccount account,
    IIdentityService identity,
    AuthenticatorDrafts drafts,
    TimeProvider timeProvider,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    FreshSignIns fresh) : IRequestHandler<StartReplacingAuthenticatorCommand, Result<AuthenticatorDraftDto>>
{
    /// <inheritdoc />
    public async Task<Result<AuthenticatorDraftDto>> HandleAsync(StartReplacingAuthenticatorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (!user.TwoFactorEnabled)
        {
            return Error.Validation(Texts.T("Спершу підключіть застосунок-автентифікатор."));
        }

        // Before a recovery code is used up for nothing: the replacement ends the other sign-ins.
        if (await fresh.FindRefusalAsync(null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var digits = SignInFlow.NormalizeCode(request.Code);
        bool confirmed;
        if (digits.Length == 6 && digits.All(char.IsAsciiDigit))
        {
            confirmed = await identity.VerifyAuthenticatorCodeAsync(user, digits);
        }
        else
        {
            var left = Math.Max(0, await identity.CountRecoveryCodesAsync(user) - 1);
            confirmed = await identity.UseRecoveryCodeAsync(user, request.Code, () =>
            {
                audit.Add(AuditActions.RecoveryCodeUsed, nameof(User), user.Id.ToString(), "Заміна автентифікатора");
                if (outbox.IsEnabled)
                {
                    outbox.Enqueue(AccountSecurityEmails.RecoveryCodeUsed(user, left, emailOptions.Value.SiteUrl));
                }
            });
        }

        if (!confirmed)
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (заміна автентифікатора)", cancellationToken);
            return StepUpRefusal.Of(user, timeProvider.GetUtcNow());
        }

        var key = identity.NewAuthenticatorKey();
        var (token, expiresAt) = drafts.Issue(user, key);
        return new AuthenticatorDraftDto(token, expiresAt, AuthenticatorQrCode.Describe(user.Email!, key));
    }
}
