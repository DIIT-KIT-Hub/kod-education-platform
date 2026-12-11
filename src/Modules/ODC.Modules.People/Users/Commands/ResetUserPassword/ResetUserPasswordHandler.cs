using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserPassword;

/// <summary>
/// Removes the password and tells the owner.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ResetUserPasswordHandler(ICurrentUser currentUser, IIdentityService identity, UserDirectory directory, IAuditLogger audit)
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

        // The notice goes into the save that removes the password (review R4-Q03): never a reset without its notice.
        directory.QueuePasswordResetNotice(user.Value);
        var result = await identity.RemovePasswordAsync(user.Value);
        if (!result.IsSuccess)
        {
            directory.DiscardNotices();
            return result.Error;
        }

        await audit.WriteAsync(AuditActions.PasswordReset, currentUser.Id, currentUser.DisplayName, $"Скинуто пароль {user.Value.Email}", cancellationToken);
        return Result.Success();
    }
}
