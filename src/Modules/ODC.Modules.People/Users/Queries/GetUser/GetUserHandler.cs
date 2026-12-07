using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// Reads the account when it has a position in the scope.
/// </summary>
/// <param name="db">The master database (the account).</param>
/// <param name="organization">The organization's database (individual permissions, units).</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="permissions">Resolves effective permissions.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetUserHandler(
    MasterDbContext db,
    OrganizationDbContext organization,
    Catalog catalog,
    PositionDirectory directory,
    ICurrentUser currentUser,
    IPermissionResolver permissions,
    IAccessScope accessScope,
    TimeProvider timeProvider) : IRequestHandler<GetUserQuery, Result<UserDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<UserDetailsDto>> HandleAsync(GetUserQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        var positions = await directory.GetAllAsync(id, cancellationToken);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.View, cancellationToken);
        if (user is null || !scope.Overlaps(positions.Select(static p => p.UnitId)))
        {
            return UserDirectory.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var effective = await permissions.GetEffectivePermissionsAsync(id, cancellationToken);
        var hierarchy = await UnitHierarchy.LoadAsync(organization, catalog, cancellationToken);
        var member = await organization.Members.AsNoTracking().Include(static m => m.PermissionOverrides).FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        var manageScope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var securityScope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Security, cancellationToken);
        var units = positions.Select(static p => p.UnitId).ToList();
        var withinHierarchy = id == currentUser.Id || effective.All(currentUser.Has);

        return new UserDetailsDto(
            user.Id,
            user.Email!,
            user.LastName,
            user.FirstName,
            user.MiddleName,
            user.FullName,
            user.PhoneNumber,
            user.TaxNumber,
            user.IsActive,
            user.TwoFactorEnabled,
            user.AwaitsActivation,
            user.LockoutEnd > now,
            user.CreatedAt,
            user.LastSignInAt,
            positions
                .Select(p =>
                {
                    var owner = hierarchy.OrganizationOf(p.UnitId);
                    return new UserPositionDto(
                        p.UnitId,
                        p.UnitName,
                        new UnitRefDto(owner, hierarchy.Names.GetValueOrDefault(owner, string.Empty)),
                        p.RoleId,
                        StoredText.Display(p.RoleName) ?? p.RoleName,
                        p.Title,
                        p.IsPrimary,
                        manageScope.Contains(p.UnitId));
                })
                .ToList(),
            member is null ? [] : [.. UserDirectory.Overrides(member, PermissionClaimTypes.Permission)],
            member is null ? [] : [.. UserDirectory.Overrides(member, PermissionClaimTypes.DeniedPermission)],
            [.. effective],
            CanEditAccount: withinHierarchy && manageScope.Covers(units),
            CanEditPositions: withinHierarchy && manageScope.Overlaps(units),
            CanManageSecurity: withinHierarchy && securityScope.Covers(units),
            PhotoId: user.PhotoId);
    }
}
