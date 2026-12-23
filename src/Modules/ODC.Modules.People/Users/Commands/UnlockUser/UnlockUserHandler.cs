using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.UnlockUser;

/// <summary>
/// Lifts the locks wrong passwords and codes left on the account; its sessions and its password stay.
/// </summary>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UnlockUserHandler(IIdentityService identity, UserDirectory directory, IAuditLogger audit)
    : IRequestHandler<UnlockUserCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UnlockUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        // The entry goes into the save that lifts the lock (review R4-W05).
        audit.Add(AuditActions.UserStatusChanged, nameof(User), user.Value.Id.ToString(), $"Знято блокування входу {user.Value.Email}", AuditTrail.Platform);
        await identity.UnlockAsync(user.Value);
        return Result.Success();
    }
}
