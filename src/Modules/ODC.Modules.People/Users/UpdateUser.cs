using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Kernel;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users;

/// <summary>
/// Replaces the account data and positions. An administrator of some of the account's organizations changes only the
/// positions there; the rest of the account belongs to whoever manages all of them.
/// </summary>
public static class UpdateUser
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The account.</param>
    /// <param name="User">The new data.</param>
    [RequirePermission(Permissions.Users.Manage)]
    public sealed record Command(Guid Id, SaveUserCommand User) : ICommand<Result>;

    /// <summary>
    /// Validates the change against the scope and saves it.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="identity">The identity store.</param>
    /// <param name="accessScope">The administration scopes.</param>
    /// <param name="directory">The user administration rules.</param>
    /// <param name="audit">The audit logger.</param>
    internal sealed class Handler(
        MasterDbContext db,
        ICurrentUser currentUser,
        IIdentityService identity,
        IAccessScope accessScope,
        UserDirectory directory,
        IAuditLogger audit) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var (id, command) = (request.Id, request.User);
            var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
            var user = await directory.LoadForManagementAsync(id, scope, requireWholeAccount: false, cancellationToken);
            if (!user.IsSuccess)
            {
                return user.Error;
            }

            var email = EmailAddress.Normalize(command.Email);
            if (email is null)
            {
                return Error.Validation(Texts.T("Вкажіть коректну адресу електронної пошти."));
            }

            var normalizedEmail = email.ToUpperInvariant();
            if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail && u.Id != id, cancellationToken))
            {
                return Error.Conflict(Texts.T("Користувач із такою електронною поштою вже існує."));
            }

            // Positions outside the managed organizations stay as they are; the command may only repeat them.
            var entity = user.Value;
            var member = await directory.MemberOfAsync(entity, cancellationToken);
            var foreign = member.Positions.Where(p => !scope.Contains(p.OrganizationUnitId)).ToList();
            if (command.Positions.Any(p => !scope.Contains(p.UnitId) && !foreign.Exists(f => f.OrganizationUnitId == p.UnitId && f.RoleId == p.RoleId)))
            {
                return Error.Forbidden(Texts.T(UserDirectory.OutsideScopeMessage));
            }

            var managed = command.Positions.Where(p => scope.Contains(p.UnitId)).ToList();
            if (!scope.IsCabinetWide && foreign.Count + managed.Count == 0)
            {
                return Error.Validation(Texts.T(UserDirectory.NoPositionsMessage));
            }

            var wholeAccount = foreign.Count == 0 && await directory.WholeAccountHereAsync(id, scope, cancellationToken);
            if (!wholeAccount && !directory.IsAccountUnchanged(entity, member, email, command))
            {
                return Error.Forbidden(Texts.T(UserDirectory.SharedAccountMessage));
            }

            if (await directory.ValidatePositionsAsync(managed, cancellationToken) is { } positionError)
            {
                return positionError;
            }

            if (await directory.DropsLastPlatformAdministratorAsync(id, [.. foreign.Select(static p => p.RoleId), .. managed.Select(static p => p.RoleId)], cancellationToken))
            {
                return Error.Validation(Texts.T("Це останній адміністратор усіх організацій: спершу призначте іншого, а тоді змінюйте його посади."));
            }

            var foreignPrimary = foreign.Exists(static p => p.IsPrimary);
            var positions = foreign
                .Select(static p => (p.OrganizationUnitId, p.RoleId, p.Title, p.IsPrimary))
                .Concat(managed.Select(p => (p.UnitId, p.RoleId, p.Title, p.IsPrimary && !foreignPrimary)))
                .ToList();

            return await DomainErrors.GuardAsync(async () =>
            {
                if (wholeAccount)
                {
                    entity.Email = email;
                    entity.UserName = email;
                    entity.UpdatePersonalData(command.LastName, command.FirstName, command.MiddleName, command.PhoneNumber);
                    if (currentUser.Has(Permissions.Roles.Manage))
                    {
                        member.SetPermissionOverrides(command.GrantedPermissions, command.DeniedPermissions);
                    }
                }

                member.SetPositions(positions);
                audit.Add(AuditActions.UserUpdated, nameof(User), entity.Id.ToString(), $"Змінено {entity.Email}", AuditTrail.Organization);
                var updated = await identity.UpdateAsync(entity);
                if (updated.IsSuccess)
                {
                    await directory.SaveMembersAsync(cancellationToken);
                }

                return updated;
            });
        }
    }

    /// <summary>
    /// <c>PUT /api/v1/users/{id}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUsers(api).MapPut("{id:guid}", HandleAsync).RequirePermission(Permissions.Users.Manage);

        /// <summary>
        /// Replaces the account data and positions.
        /// </summary>
        /// <param name="id">The identifier.</param>
        /// <param name="user">The account.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            Guid id,
            SaveUserCommand user,
            IRequestHandler<Command, Result> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(id, user), cancellationToken)).ToNoContent();
    }
}
