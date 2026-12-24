using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;

/// <summary>
/// Confirms the sign-in with a passkey of the very account: the device verified the person, so it stands for the code.
/// The use is recorded on the passkey as it is now, so one removed meanwhile or a copy whose counter did not grow confirms
/// nothing. Nothing here can be guessed, so a refusal counts toward no lock.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="passkeys">Checks the answer.</param>
/// <param name="ceremonies">The challenge this browser was given.</param>
/// <param name="signIns">The sign-ins.</param>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ConfirmStepUpWithPasskeyHandler(
    MasterDbContext db,
    ProfileAccount account,
    IIdentityService identity,
    IPasskeyHandler<User> passkeys,
    PasskeyCeremonies ceremonies,
    RefreshTokenStore signIns,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider,
    IAuditLogger audit,
    ILogger<ConfirmStepUpWithPasskeyHandler> logger) : IRequestHandler<ConfirmStepUpWithPasskeyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmStepUpWithPasskeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await ceremonies.TakeAsync(PasskeyCeremony.StepUp, user.Id, cancellationToken) is not { } state)
        {
            return Failed();
        }

        var assertion = await passkeys.PerformAssertionAsync(new PasskeyAssertionContext
        {
            HttpContext = httpContextAccessor.HttpContext!,
            CredentialJson = request.Credential,
            AssertionState = state,
        });
        if (assertion.Failure?.InnerException is OperationCanceledException)
        {
            // The check was cut off and decided nothing; a refusal is audited though the client is gone (review R1-C01).
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (!assertion.Succeeded || assertion.User.Id != user.Id)
        {
            LogRefused(logger, user.Id, assertion.Failure?.Message ?? "it belongs to another account");
            await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, "Ключ доступу не прийнято (важлива дія)", cancellationToken);
            return Failed();
        }

        var used = assertion.Passkey;
        var recorded = await identity.UpdateAsync(user, async () =>
        {
            audit.Discard();
            var passkey = await db.Passkeys.FirstOrDefaultAsync(p => p.UserId == user.Id && p.CredentialId == used.CredentialId, CancellationToken.None);
            if (passkey is null || !user.TwoFactorEnabled || !passkey.RecordUse(used.SignCount, used.IsBackedUp, timeProvider.GetUtcNow()))
            {
                return Failed();
            }

            audit.Add(AuditActions.StepUpConfirmed, nameof(Passkey), passkey.Id.ToString(), $"Ключ доступу «{passkey.Name}»");
            return Result.Success();
        });
        if (!recorded.IsSuccess)
        {
            audit.Discard();
            return recorded;
        }

        // Not the request's token: the use of the passkey is audited as this confirmation (review R1-C01).
        return await signIns.ConfirmAsync(request.SignInId, user.Id, CancellationToken.None) ? Result.Success() : Error.Unauthorized();
    }

    /// <summary>
    /// The answer to every refused passkey.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Failed()
        => Error.Validation(Texts.T("Ключ доступу не підтвердив, що це Ви. Спробуйте ще раз або введіть код із застосунку."), PasskeyCeremonies.FailedCode);

    /// <summary>
    /// Logs why an answer was refused.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    /// <param name="reason">The reason.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A passkey of account {UserId} confirmed nothing: {Reason}")]
    private static partial void LogRefused(ILogger logger, Guid userId, string reason);
}
