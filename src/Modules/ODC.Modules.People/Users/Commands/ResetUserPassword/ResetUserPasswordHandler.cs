using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserPassword;

/// <summary>
/// Removes the password and tells the owner.
/// </summary>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ResetUserPasswordHandler(IIdentityService identity, UserDirectory directory, IAuditLogger audit)
    : IRequestHandler<ResetUserPasswordCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        // The notice and the audit entry go into the save that removes the password (reviews R4-Q03, R4-W05): never a reset
        // without them.
        directory.QueuePasswordResetNotice(user.Value);
        audit.Add(AuditActions.PasswordReset, nameof(User), user.Value.Id.ToString(), $"Скинуто пароль {user.Value.Email}", AuditTrail.Platform);
        var result = await identity.RemovePasswordAsync(user.Value);
        if (!result.IsSuccess)
        {
            directory.DiscardNotices();
            audit.Discard();
        }

        return result;
    }
}
