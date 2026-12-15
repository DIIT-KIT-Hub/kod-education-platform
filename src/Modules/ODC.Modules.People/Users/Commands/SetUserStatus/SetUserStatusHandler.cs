using ODC.Modules.People.Users.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.SetUserStatus;

/// <summary>
/// Changes the state of a whole account in the scope.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SetUserStatusHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccessScope accessScope,
    UserDirectory directory,
    IAuditLogger audit) : IRequestHandler<SetUserStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SetUserStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, isActive) = (request.Id, request.IsActive);
        if (id == currentUser.Id && !isActive)
        {
            return Error.Validation(Texts.T("Ви не можете заблокувати власний обліковий запис."));
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var user = await directory.LoadForManagementAsync(id, scope, requireWholeAccount: true, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        user.Value.SetActive(isActive);
        audit.Add(AuditActions.UserStatusChanged, nameof(User), id.ToString(), isActive ? $"Розблоковано {user.Value.Email}" : $"Заблоковано {user.Value.Email}");
        var result = await identity.UpdateAsync(user.Value);
        if (!result.IsSuccess)
        {
            audit.Discard();
        }
        else if (!isActive)
        {
            await identity.InvalidateSessionsAsync(user.Value);
        }

        return result;
    }
}
