using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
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
/// password itself.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
internal sealed class ChangePasswordHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    IIdentityService identity,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions) : IRequestHandler<ChangePasswordCommand, Result>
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

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return Error.Validation(Texts.T("Новий пароль має відрізнятися від поточного."));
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
