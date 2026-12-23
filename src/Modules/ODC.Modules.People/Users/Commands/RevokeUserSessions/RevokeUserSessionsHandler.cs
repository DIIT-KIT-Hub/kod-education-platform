using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.RevokeUserSessions;

/// <summary>
/// Changes the security stamp. The locks of the account stay (review SF-3): with them it forgot the wrong codes of whoever was
/// guessing, without the fresh confirmation every other help to a sign-in needs; <c>UnlockUser</c> lifts them.
/// </summary>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RevokeUserSessionsHandler(IIdentityService identity, UserDirectory directory, IAuditLogger audit)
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

        // The entry goes into the save that ends the sessions (review R4-W05).
        audit.Add(AuditActions.SessionRevoked, nameof(User), user.Value.Id.ToString(), $"Завершено всі входи {user.Value.Email}", AuditTrail.Platform);
        await identity.InvalidateSessionsAsync(user.Value);
        return Result.Success();
    }
}
