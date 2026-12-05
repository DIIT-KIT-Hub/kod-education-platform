using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Kernel;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles;

/// <summary>
/// Replaces a role's name, description and permissions. The permissions of a request are read per organization (the
/// access cache is dropped, so at once); the platform-wide ones travel in the access token, so holders who lose one have
/// their sessions ended.
/// </summary>
public static class UpdateRole
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The role.</param>
    /// <param name="Role">The new data.</param>
    [RequirePermission(Permissions.Roles.Manage)]
    public sealed record Command(Guid Id, SaveRoleCommand Role) : ICommand<Result>;

    /// <summary>
    /// Validates the name and saves the role.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="audit">The audit logger.</param>
    /// <param name="cache">The cache of permissions per organization.</param>
    /// <param name="across">Reads every organization (the holders of the role).</param>
    /// <param name="identity">The identity store (ends the sessions of holders).</param>
    internal sealed class Handler(MasterDbContext db, IAuditLogger audit, AccessCache cache, IAcrossOrganizations across, IIdentityService identity) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var data = request.Role;
            var role = await db.Roles.Include(static r => r.Permissions).FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
            if (role is null)
            {
                return RoleRules.NotFound();
            }

            if (await RoleRules.NameTakenAsync(db, data.Name, request.Id, cancellationToken))
            {
                return RoleRules.NameTaken(data.Name);
            }

            var before = role.Permissions.Select(static p => p.ClaimValue).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var saved = await DomainErrors.GuardAsync(async () =>
            {
                role.Update(data.Name, data.Description, data.IsLeadership);
                role.SetPermissions(data.Permissions);
                audit.Add(AuditActions.RoleChanged, nameof(Role), role.Id.ToString(), $"Змінено роль «{role.Name}»: {string.Join(", ", role.Permissions.Select(static p => p.ClaimValue))}");
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            });
            if (!saved.IsSuccess)
            {
                return saved;
            }

            cache.Changed();
            before.ExceptWith(role.Permissions.Select(static p => p.ClaimValue).OfType<string>());
            if (before.Overlaps(OrganizationPermissions.PlatformWide))
            {
                await EndHolderSessionsAsync(role.Id, cancellationToken);
            }

            return saved;
        }

        /// <summary>
        /// Ends the sessions of everyone holding the role anywhere: a platform-wide permission they lost would stay in
        /// their access tokens otherwise.
        /// </summary>
        /// <param name="roleId">The role.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        private async Task EndHolderSessionsAsync(Guid roleId, CancellationToken cancellationToken)
        {
            var holders = (await across.EveryAsync(
                    organization => organization.StaffPositions.AsNoTracking().Where(p => p.RoleId == roleId).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken),
                    cancellationToken))
                .SelectMany(static p => p.Value)
                .Distinct()
                .ToList();
            foreach (var user in await db.Users.Where(u => holders.Contains(u.Id)).ToListAsync(cancellationToken))
            {
                await identity.InvalidateSessionsAsync(user);
            }
        }
    }

    /// <summary>
    /// <c>PUT /api/v1/roles/{id}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapPut("{id:guid}", HandleAsync);

        /// <summary>
        /// Replaces a role's name, description and permissions.
        /// </summary>
        /// <param name="id">The identifier.</param>
        /// <param name="role">The role.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            Guid id,
            SaveRoleCommand role,
            IRequestHandler<Command, Result> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(id, role), cancellationToken)).ToNoContent();
    }
}
