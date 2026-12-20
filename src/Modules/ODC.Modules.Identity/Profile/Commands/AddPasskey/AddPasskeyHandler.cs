using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.AddPasskey;

/// <summary>
/// Adds the passkey the browser made for the challenge of <see cref="StartAddingPasskeyHandler"/>. It is saved with the
/// account (a new concurrency stamp), only while the sign-in of the request stands (review R1-A02), so an administrator's
/// reset racing it leaves no passkey behind; the audit entry and the notice to the owner go into the same save.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="passkeys">Checks the answer.</param>
/// <param name="ceremonies">The challenge this browser was given.</param>
/// <param name="httpContextAccessor">The current request.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class AddPasskeyHandler(
    MasterDbContext db,
    ProfileAccount account,
    IIdentityService identity,
    IPasskeyHandler<User> passkeys,
    PasskeyCeremonies ceremonies,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider timeProvider,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    ILogger<AddPasskeyHandler> logger) : IRequestHandler<AddPasskeyCommand, Result>
{
    /// <summary>
    /// The error code of an answer that adds nothing.
    /// </summary>
    public const string FailedCode = "passkey_not_added";

    /// <inheritdoc />
    public async Task<Result> HandleAsync(AddPasskeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await ceremonies.TakeAsync(PasskeyCeremony.Registration, user.Id, cancellationToken) is not { } state)
        {
            return Failed();
        }

        var attestation = await passkeys.PerformAttestationAsync(new PasskeyAttestationContext
        {
            HttpContext = httpContextAccessor.HttpContext!,
            CredentialJson = request.Credential,
            AttestationState = state,
        });
        cancellationToken.ThrowIfCancellationRequested();
        if (!attestation.Succeeded)
        {
            LogRefused(logger, user.Id, attestation.Failure.Message);
            return Failed();
        }

        var made = attestation.Passkey;
        Result saved;
        try
        {
            saved = await DomainErrors.RunGuardedAsync(() => identity.UpdateAsync(user, async () =>
            {
                // Decided on the account as it is now, in every attempt; what a former attempt added goes.
                outbox.Discard();
                audit.Discard();
                if (!user.TwoFactorEnabled)
                {
                    return Failed();
                }

                if (await db.Passkeys.CountAsync(p => p.UserId == user.Id, cancellationToken) >= Passkey.MaxPerAccount)
                {
                    return ProfileAccount.TooManyPasskeys();
                }

                var passkey = new Passkey(
                    user.Id,
                    made.CredentialId,
                    made.PublicKey,
                    request.Name,
                    made.SignCount,
                    made.Transports,
                    made.IsBackupEligible,
                    made.IsBackedUp,
                    timeProvider.GetUtcNow());
                db.Passkeys.Add(passkey);
                audit.Add(AuditActions.PasskeyAdded, nameof(Passkey), passkey.Id.ToString(), $"Ключ доступу «{passkey.Name}»");
                if (outbox.IsEnabled)
                {
                    outbox.Enqueue(AccountEmails.PasskeyChanged(user, passkey.Name, added: true, emailOptions.Value.SiteUrl));
                }

                return Result.Success();
            }));
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, Passkey.CredentialIndex))
        {
            // One credential sent to two accounts at once; Identity refuses it when the other one is saved already.
            saved = Failed();
        }

        if (!saved.IsSuccess)
        {
            outbox.Discard();
            audit.Discard();
        }

        return saved;
    }

    /// <summary>
    /// The refusal of an answer that adds nothing.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Failed()
        => Error.Validation(Texts.T("Не вдалося додати ключ доступу. Почніть спочатку."), FailedCode);

    /// <summary>
    /// Logs why Identity refused an answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    /// <param name="reason">The reason.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A new passkey of account {UserId} was refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, Guid userId, string reason);
}
