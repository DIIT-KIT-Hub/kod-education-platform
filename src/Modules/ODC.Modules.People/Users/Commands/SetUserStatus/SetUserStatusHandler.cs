using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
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
/// Changes the state of a whole account in the scope. An account that awaits activation is told of it as it is unblocked,
/// by the save that unblocks it (review R1-A01): the password reset or the invitation that came while it was blocked called
/// it to no activation. A blocked account loses its sign-ins in the save that blocks it (review SF-9).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
internal sealed class SetUserStatusHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccessScope accessScope,
    UserDirectory directory,
    IAuditLogger audit,
    PlatformAdministrators administrators) : IRequestHandler<SetUserStatusCommand, Result>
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

        // Blocking may take the last administrator of the platform away (audit finding TEN-03); unblocking never does.
        await using var hold = isActive ? null : await administrators.HoldAsync(cancellationToken);
        if (!isActive && hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var user = await directory.LoadForManagementAsync(id, scope, requireWholeAccount: true, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        if (hold is not null && await hold.CheckAsync(new AdministratorsChange { Barred = new HashSet<Guid> { id } }, cancellationToken) is { IsSuccess: false } last)
        {
            return last;
        }

        var account = user.Value;
        var result = await (isActive ? identity.UpdateAsync(account, Change) : identity.UpdateAndEndSessionsAsync(account, Change));
        if (!result.IsSuccess)
        {
            directory.DiscardNotices();
            audit.Discard();
        }

        return result;

        Task<Result> Change()
        {
            // Made again on the account read again after a lost race (a parallel check of a code): what a former attempt
            // queued goes, the attempt queues its own.
            directory.DiscardNotices();
            audit.Discard();
            var unblocked = isActive && !account.IsActive;
            account.SetActive(isActive);
            if (unblocked)
            {
                directory.QueueActivationCall(account);
            }

            audit.Add(AuditActions.UserStatusChanged, nameof(User), id.ToString(), isActive ? $"Розблоковано {account.Email}" : $"Заблоковано {account.Email}");
            return Task.FromResult(Result.Success());
        }
    }
}
