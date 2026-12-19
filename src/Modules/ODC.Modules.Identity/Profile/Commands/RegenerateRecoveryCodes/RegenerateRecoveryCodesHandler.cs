using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;

/// <summary>
/// Verifies the code (single use) and generates new codes.
/// </summary>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RegenerateRecoveryCodesHandler(ProfileAccount account, IIdentityService identity, IAuditLogger audit) : IRequestHandler<RegenerateRecoveryCodesCommand, Result<IReadOnlyList<string>>>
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
            return Error.Validation(Texts.T("Спочатку підключіть застосунок-автентифікатор."));
        }

        if (!await identity.VerifyAuthenticatorCodeAsync(user, request.AuthenticatorCode))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (нові резервні коди)", cancellationToken);
            return Error.Validation(Texts.T("Код неправильний або вже використаний. Введіть наступний код із застосунку."));
        }

        var codes = await identity.GenerateRecoveryCodesAsync(user);
        if (codes.Count == 0)
        {
            // Not saved after every attempt: the former codes stay, and an empty list must not pass for new ones.
            return Error.Concurrency();
        }

        // Not the request's token: the codes are replaced, a cancelled request must not leave that unaudited.
        await audit.WriteAsync(AuditActions.RecoveryCodesGenerated, user.Id, user.FullName, null, CancellationToken.None);
        return Result<IReadOnlyList<string>>.Success(codes);
    }
}
