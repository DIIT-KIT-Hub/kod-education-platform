using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;

/// <summary>
/// Begins adding a passkey after the authenticator's code is confirmed (single use): a passkey signs in without the
/// password and the code, so a stolen session alone must not add one. The challenge kept for this account is the proof of
/// the code for the second step.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="passkeys">Makes the options.</param>
/// <param name="ceremonies">Keeps the challenge.</param>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class StartAddingPasskeyHandler(
    MasterDbContext db,
    ProfileAccount account,
    IIdentityService identity,
    IPasskeyHandler<User> passkeys,
    PasskeyCeremonies ceremonies,
    IHttpContextAccessor httpContextAccessor,
    IAuditLogger audit) : IRequestHandler<StartAddingPasskeyCommand, Result<PasskeyOptionsDto>>
{
    /// <inheritdoc />
    public async Task<Result<PasskeyOptionsDto>> HandleAsync(StartAddingPasskeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await db.Passkeys.CountAsync(p => p.UserId == user.Id, cancellationToken) >= Passkey.MaxPerAccount)
        {
            return ProfileAccount.TooManyPasskeys();
        }

        if (!user.TwoFactorEnabled)
        {
            return Error.Validation(Texts.T("Спершу підключіть застосунок-автентифікатор."));
        }

        if (!await identity.VerifyAuthenticatorCodeAsync(user, request.AuthenticatorCode))
        {
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Неправильний код підтвердження (новий ключ доступу)", cancellationToken);
            return Error.Validation(Texts.T("Код неправильний або вже використаний. Введіть наступний код із застосунку."));
        }

        var options = await passkeys.MakeCreationOptionsAsync(
            new PasskeyUserEntity { Id = user.Id.ToString(), Name = user.Email!, DisplayName = user.FullName },
            httpContextAccessor.HttpContext!);
        ceremonies.Begin(PasskeyCeremony.Registration, user.Id, options.AttestationState!);
        return new PasskeyOptionsDto(options.CreationOptionsJson);
    }
}
