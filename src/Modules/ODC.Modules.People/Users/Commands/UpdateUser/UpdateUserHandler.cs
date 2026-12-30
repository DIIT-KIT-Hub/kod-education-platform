using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.UpdateUser;

/// <summary>
/// Validates the change against the scope and saves it.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="addresses">What a typed address tells of the accounts elsewhere (audit finding TEN-05).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="activationRequests">The activation requests (closed when the address changes).</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
/// <param name="context">The organization of the request.</param>
internal sealed class UpdateUserHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccessScope accessScope,
    UserDirectory directory,
    AccountAddresses addresses,
    IAuditLogger audit,
    IActivationRequests activationRequests,
    PlatformAdministrators administrators,
    OrganizationContext context) : IRequestHandler<UpdateUserCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, command) = (request.Id, request.User);

        // Before anything is read: the person may be a platform administrator, or become one meanwhile, and the positions
        // read below are replaced as they are read here (audit finding TEN-03).
        await using var hold = await administrators.HoldAsync(cancellationToken);
        if (hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var user = await directory.LoadForManagementAsync(id, scope, requireWholeAccount: false, cancellationToken);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        // The card shows the taxpayer number only to its owner and to whoever may change the account as a whole (review
        // R2-V02), so the revision holds it only for them.
        var entity = user.Value;
        var member = await directory.GetMemberAsync(entity, cancellationToken);
        var foreign = member.Positions.Where(p => !scope.Contains(p.OrganizationUnitId)).ToList();
        var wholeAccount = foreign.Count == 0 && await directory.CanChangeWholeAccountAsync(id, scope, cancellationToken);
        if (Revisions.IsStale(request.Revision, UserDirectory.RevisionOf(entity, member, taxNumberShown: wholeAccount || id == currentUser.Id)))
        {
            return Error.Concurrency();
        }

        var email = EmailAddress.Normalize(command.Email);
        if (email is null)
        {
            return Error.Validation(EmailAddress.Refusal(command.Email));
        }

        // One's own address is the sign-in name: the profile asks for a code before it moves (audit AUTH-01).
        if (id == currentUser.Id && !string.Equals(entity.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation(Texts.T("Власну електронну пошту змінюйте в профілі: там потрібно підтвердити, що це Ви."), UserDirectory.OwnAccountCode);
        }

        // Positions outside the managed organizations stay as they are; the command may only repeat them.
        if (command.Positions.Any(p => !scope.Contains(p.UnitId) && !foreign.Exists(f => f.OrganizationUnitId == p.UnitId && f.RoleId == p.RoleId)))
        {
            return Error.Forbidden(Texts.T(UserDirectory.OutsideScopeMessage));
        }

        var managed = command.Positions.Where(p => scope.Contains(p.UnitId)).ToList();
        if (!scope.IsCabinetWide && foreign.Count + managed.Count == 0)
        {
            return Error.Validation(Texts.T(UserDirectory.NoPositionsMessage));
        }

        if (!wholeAccount && !directory.IsAccountUnchanged(entity, member, email, command, taxNumberVisible: id == currentUser.Id))
        {
            return Error.Forbidden(Texts.T(UserDirectory.SharedAccountMessage));
        }

        if (await directory.ValidatePositionsAsync(managed, cancellationToken) is { } positionError)
        {
            return positionError;
        }

        // The number is checked only when it changes (review R2-V03): one held by another account too never blocks an
        // edit of the name or the positions.
        if (wholeAccount && await directory.ValidateTaxNumberChangeAsync(command.TaxNumber, entity, scope, cancellationToken) is { } taxNumberError)
        {
            return taxNumberError;
        }

        // The address is looked up last, and only a new one (audit finding TEN-05).
        if (!string.Equals(entity.Email, email, StringComparison.OrdinalIgnoreCase)
            && await addresses.CheckIsFreeAsync(email, scope, "Зміна пошти користувача", cancellationToken) is { } addressError)
        {
            return addressError;
        }

        var adjustsPermissions = wholeAccount && currentUser.Has(Permissions.Roles.Manage);
        var change = new AdministratorsChange
        {
            Organization = context.Require().Id,
            People = new Dictionary<Guid, StaffAfterChange>
            {
                [id] = new(
                    [.. foreign.Select(static p => p.RoleId), .. managed.Select(static p => p.RoleId)],
                    adjustsPermissions ? command.GrantedPermissions.Contains(Permissions.Administration.AllOrganizations) : null,
                    adjustsPermissions ? command.DeniedPermissions.Contains(Permissions.Administration.AllOrganizations) : null),
            },
        };
        if (await hold.CheckAsync(change, cancellationToken) is { IsSuccess: false } last)
        {
            return last;
        }

        var foreignPrimary = foreign.Exists(static p => p.IsPrimary);
        var positions = foreign
            .Select(static p => (p.OrganizationUnitId, p.RoleId, p.Title, p.IsPrimary))
            .Concat(managed.Select(p => (p.UnitId, p.RoleId, p.Title, p.IsPrimary!.Value && !foreignPrimary)))
            .ToList();

        var checkedProfile = ProfileOf(entity);
        var saved = await DomainErrors.RunGuardedAsync(async () =>
        {
            if (adjustsPermissions)
            {
                member.SetPermissionOverrides(command.GrantedPermissions, command.DeniedPermissions);
            }

            member.SetPositions(positions);

            // The account and what goes with it, in one transaction; made again on the account read again when a parallel
            // request changed it meanwhile: a check of an activation or a second-factor code counts itself there, and the
            // card answered 409 for it (review R1-X02). What was checked above is the profile itself: one another
            // administrator (or the owner) changed since is a real conflict, which the card shows.
            var updated = await identity.UpdateAsync(entity, async () =>
            {
                directory.DiscardNotices();
                audit.Discard();
                if (ProfileOf(entity) != checkedProfile)
                {
                    return Error.Concurrency();
                }

                if (wholeAccount)
                {
                    // The former address the owner proved is told, in the save of the change (review R4-Q03).
                    // A new address is unproven until the owner confirms it in the profile (review R1-X01).
                    var previous = entity.Email;
                    var previousConfirmed = entity.EmailConfirmed;
                    entity.ChangeEmail(email);
                    directory.QueueEmailChangedNotice(entity, previous, previousConfirmed);
                    entity.UpdatePersonalData(command.LastName, command.FirstName, command.MiddleName, command.PhoneNumber);
                    entity.SetTaxNumber(command.TaxNumber);

                    // A code e-mailed to the former address opens nothing once it is no longer the account's (review R1-W01).
                    await activationRequests.CloseForChangedEmailAsync(entity, previous, cancellationToken);
                }

                audit.Add(AuditActions.UserUpdated, nameof(User), entity.Id.ToString(), $"Змінено {entity.Email}", AuditTrail.Organization);
                return Result.Success();
            });
            if (updated.IsSuccess)
            {
                await directory.SaveMembersAsync(cancellationToken);
            }

            return updated;
        });

        if (!saved.IsSuccess)
        {
            directory.DiscardNotices();
            audit.Discard();
        }

        return saved;
    }

    /// <summary>
    /// What the card validated and shows of an account: compared before every attempt of its save.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The values.</returns>
    private static (string? Email, string LastName, string FirstName, string? MiddleName, string? PhoneNumber, string? TaxNumber, bool IsActive) ProfileOf(User user)
        => (user.Email, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, user.TaxNumber, user.IsActive);
}
