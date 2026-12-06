using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.RevokeUserSessions;

/// <summary>
/// Changes the security stamp and unlocks the account.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RevokeUserSessionsHandler(ICurrentUser currentUser, IIdentityService identity, UserDirectory directory, IAuditLogger audit)
    : IRequestHandler<RevokeUserSessionsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeUserSessionsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        await identity.InvalidateSessionsAsync(user.Value);
        await identity.UnlockAsync(user.Value);
        await audit.WriteAsync(AuditActions.SessionRevoked, currentUser.Id, currentUser.DisplayName, $"Завершено всі входи {user.Value.Email}", cancellationToken);
        return Result.Success();
    }
}
