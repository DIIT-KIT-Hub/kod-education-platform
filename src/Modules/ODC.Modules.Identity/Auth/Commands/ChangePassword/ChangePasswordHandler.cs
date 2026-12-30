using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// Changes the password. The audit entry and the notice to the owner (audit AUTH-03) are written by the save of the new
/// password itself. A new password ends the other sign-ins, so one on a new device waits like any other end of them
/// (<see cref="FreshSignIns"/>). The password of a directory is changed in the directory: a new one here would open nothing.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="directories">Whose password is a directory's.</param>
/// <param name="fresh">Keeps a sign-in on a new device from ending those of earlier ones.</param>
internal sealed class ChangePasswordHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    IIdentityService identity,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    DirectoryAccounts directories,
    FreshSignIns fresh) : IRequestHandler<ChangePasswordCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = currentUser.Id is { } me ? await db.Users.FirstOrDefaultAsync(u => u.Id == me, cancellationToken) : null;
        if (user is null)
        {
            return Error.Unauthorized();
        }

        if (await directories.GovernsAsync(user, cancellationToken))
        {
            return DirectoryAccounts.PasswordIsDirectorys();
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return Error.Validation(Texts.T("Новий пароль має відрізнятися від поточного."));
        }

        if (await fresh.FindRefusalAsync(null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await identity.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword, () =>
        {
            audit.Add(AuditActions.PasswordChanged, nameof(User), user.Id.ToString());
            if (outbox.IsEnabled)
            {
                outbox.Enqueue(AccountSecurityEmails.PasswordChanged(user, emailOptions.Value.SiteUrl));
            }
        });
    }
}
