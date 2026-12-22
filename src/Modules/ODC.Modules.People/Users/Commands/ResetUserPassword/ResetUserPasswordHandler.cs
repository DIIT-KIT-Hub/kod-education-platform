using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ResetUserPassword;

/// <summary>
/// Removes the password and tells the owner. An account without a password cannot administer the platform until it is
/// activated again, so the last one that can keeps its password (audit finding TEN-03).
/// </summary>
/// <param name="identity">The identity store.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
internal sealed class ResetUserPasswordHandler(IIdentityService identity, UserDirectory directory, IAuditLogger audit, PlatformAdministrators administrators)
    : IRequestHandler<ResetUserPasswordCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var hold = await administrators.HoldAsync(cancellationToken);
        if (hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        if (await hold.CheckAsync(new AdministratorsChange { Barred = new HashSet<Guid> { request.Id } }, cancellationToken) is { IsSuccess: false } last)
        {
            return last;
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
