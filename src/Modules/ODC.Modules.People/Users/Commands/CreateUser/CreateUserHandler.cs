using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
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

namespace ODC.Modules.People.Users.Commands.CreateUser;

/// <summary>
/// Validates the address and positions, creates the account and sends the invitation.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateUserHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccessScope accessScope,
    UserDirectory directory,
    IAuditLogger audit) : IRequestHandler<CreateUserCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateUserCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request.User;
        var email = EmailAddress.Normalize(command.Email);
        if (email is null)
        {
            return Error.Validation(EmailAddress.Refusal(command.Email));
        }

        var normalizedEmail = email.ToUpperInvariant();
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken))
        {
            return Error.Conflict(Texts.T("Користувач із такою електронною поштою вже існує."));
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        if (command.Positions.Any(p => !scope.Contains(p.UnitId)))
        {
            return Error.Forbidden(Texts.T(UserDirectory.OutsideScopeMessage));
        }

        if (!scope.IsCabinetWide && command.Positions.Count == 0)
        {
            return Error.Validation(Texts.T(UserDirectory.NoPositionsMessage));
        }

        if (await directory.ValidatePositionsAsync(command.Positions, cancellationToken) is { } positionError)
        {
            return positionError;
        }

        if (await directory.ValidateTaxNumberAsync(command.TaxNumber, null, scope, cancellationToken) is { } taxNumberError)
        {
            return taxNumberError;
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var user = new User(email, command.LastName, command.FirstName, command.MiddleName);
            user.UpdatePersonalData(command.LastName, command.FirstName, command.MiddleName, command.PhoneNumber);
            user.SetTaxNumber(command.TaxNumber);
            var positions = command.Positions.Select(static p => (p.UnitId, p.RoleId, p.Title, p.IsPrimary)).ToList();
            var adjustsPermissions = currentUser.Has(Permissions.Roles.Manage);

            // The rules of positions and permissions are checked before the account exists.
            Apply(new Member(MemberProfile.Of(user)), positions, adjustsPermissions ? command : null);

            // The entry waits for the save of the positions: the trail of this organization names who was added to it.
            audit.Add(AuditActions.UserCreated, nameof(User), user.Id.ToString(), $"Створено {user.Email} ({user.FullName})", AuditTrail.Organization);
            var created = await identity.CreateAsync(user);
            if (!created.IsSuccess)
            {
                audit.Discard();
                return created.Error;
            }

            Apply(await directory.GetMemberAsync(user, cancellationToken), positions, adjustsPermissions ? command : null);
            await directory.SaveMembersAsync(cancellationToken);
            await directory.InviteAsync([user], cancellationToken);
            return user.Id;
        });
    }

    /// <summary>
    /// Gives a member the positions and, when the administrator may adjust them, the individual permissions.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="positions">The positions.</param>
    /// <param name="permissions">The command with the individual permissions, or null to keep none.</param>
    private static void Apply(Member member, List<(Guid UnitId, Guid RoleId, string? Title, bool IsPrimary)> positions, UserFormDto? permissions)
    {
        member.SetPositions(positions);
        if (permissions is not null)
        {
            member.SetPermissionOverrides(permissions.GrantedPermissions, permissions.DeniedPermissions);
        }
    }
}
