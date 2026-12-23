using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RemovePasskey;

/// <summary>
/// Removes a passkey of the current user, whose fresh confirmation the pipeline has checked (audit AUTH-04). The password
/// with the authenticator stays, and the sessions the passkey began go on (the person ends them with "sign out on other
/// devices").
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="account">The current user's account.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
internal sealed class RemovePasskeyHandler(
    MasterDbContext db,
    ProfileAccount account,
    IIdentityService identity,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions) : IRequestHandler<RemovePasskeyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemovePasskeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await account.LoadAsync(cancellationToken);
        if (user is null)
        {
            return Error.Unauthorized();
        }

        var saved = await identity.UpdateAsync(user, async () =>
        {
            outbox.Discard();
            audit.Discard();
            var passkey = await db.Passkeys.FirstOrDefaultAsync(p => p.Id == request.Id && p.UserId == user.Id, cancellationToken);
            if (passkey is null)
            {
                return Error.NotFound();
            }

            db.Passkeys.Remove(passkey);
            audit.Add(AuditActions.PasskeyRemoved, nameof(Passkey), passkey.Id.ToString(), $"Ключ доступу «{passkey.Name}»");
            if (outbox.IsEnabled)
            {
                outbox.Enqueue(AccountEmails.PasskeyChanged(user, passkey.Name, added: false, emailOptions.Value.SiteUrl));
            }

            return Result.Success();
        });
        if (!saved.IsSuccess)
        {
            outbox.Discard();
            audit.Discard();
        }

        return saved;
    }
}
