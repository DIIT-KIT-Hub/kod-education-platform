using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ChangePassword;

/// <summary>
/// Changes the password.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ChangePasswordHandler(MasterDbContext db, ICurrentUser currentUser, IIdentityService identity, IAuditLogger audit) : IRequestHandler<ChangePasswordCommand, Result>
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

        var result = await identity.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (result.IsSuccess)
        {
            // Not the request's token: the password is changed, a cancelled request must not leave it unaudited.
            await audit.WriteAsync(AuditActions.PasswordChanged, user.Id, user.FullName, null, CancellationToken.None);
        }

        return result;
    }
}
