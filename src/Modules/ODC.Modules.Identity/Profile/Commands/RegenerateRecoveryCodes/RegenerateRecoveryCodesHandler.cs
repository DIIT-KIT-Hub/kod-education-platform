using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;

/// <summary>
/// Verifies the code (single use) and generates new codes; the audit entry and the notice to the owner (audit AUTH-03) are
/// written by the save of the codes.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
internal sealed class RegenerateRecoveryCodesHandler(
    ProfileAccount account,
    IIdentityService identity,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions) : IRequestHandler<RegenerateRecoveryCodesCommand, Result<IReadOnlyList<string>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<string>>> HandleAsync(RegenerateRecoveryCodesCommand request, CancellationToken cancellationToken)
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

        if (!await identity.VerifyAuthenticatorCodeAsync(user, request.AuthenticatorCode))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (нові резервні коди)", cancellationToken);
            return Error.Validation(Texts.T("Код неправильний або вже використаний. Введіть наступний код із застосунку."));
        }

        var codes = await identity.GenerateRecoveryCodesAsync(user, () =>
        {
            audit.Add(AuditActions.RecoveryCodesGenerated, nameof(User), user.Id.ToString());
            if (outbox.IsEnabled)
            {
                outbox.Enqueue(AccountSecurityEmails.RecoveryCodesReplaced(user, emailOptions.Value.SiteUrl));
            }
        });
        if (codes.Count == 0)
        {
            // Not saved after every attempt: the former codes stay, and an empty list must not pass for new ones.
            return Error.Concurrency();
        }

        return Result<IReadOnlyList<string>>.Success(codes);
    }
}
