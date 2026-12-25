using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// Who may put the seal of an organization, and whose seal a document needs (scoped). The right counts where a position
/// grants it (audit finding TEN-07): nested organizations share a database, and each has a seal of its own. Nobody of
/// another organization ever puts it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles, the unit types).</param>
/// <param name="accessScope">Where the current user holds the right.</param>
internal sealed class SealKeepers(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope)
{
    /// <summary>
    /// The error code of a document whose organization has no code (ЄДРПОУ) in the structure.
    /// </summary>
    public const string CodeRequiredCode = "organization_code_required";

    /// <summary>
    /// The refusal of somebody who does not hold the right in the document's organization.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotSeal() => Error.Forbidden(Texts.T("У Вас немає права накладати печатку цієї організації."));

    /// <summary>
    /// Whether the current user holds the right to put the seal in the organization of a unit now.
    /// </summary>
    /// <param name="unitId">The unit the document is filed under.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public async Task<bool> MaySealAsync(Guid unitId, CancellationToken cancellationToken)
        => (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Seal, cancellationToken)).Contains(unitId);

    /// <summary>
    /// The people who may be asked for a seal here: active members with a position who hold the right. Never anybody of
    /// another organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their query.</returns>
    public async Task<IQueryable<Member>> GetHoldersAsync(CancellationToken cancellationToken)
        => (await db.GetMembersWithAsync(catalog, Permissions.Documents.Seal, cancellationToken)).Where(static m => m.IsActive && m.Positions.Any());

    /// <summary>
    /// Finds who of the given people keeps the seal: active members with a position who hold the right.
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="unitId">The unit of the document whose organization must be within that of the position granting the
    /// right, or <see langword="null"/> for a route that belongs to no document yet (a saved one): anywhere here.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keepers among them.</returns>
    public async Task<IReadOnlySet<Guid>> FindAsync(IReadOnlyCollection<Guid> ids, Guid? unitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        const string permission = Permissions.Documents.Seal;
        var holders = await GetHoldersAsync(cancellationToken);
        var positions = await holders.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .SelectMany(static m => m.Positions)
            .Select(static p => new { p.UserId, p.OrganizationUnitId, p.RoleId })
            .ToListAsync(cancellationToken);
        if (unitId is not { } unit)
        {
            return positions.Select(static p => p.UserId).ToHashSet();
        }

        var people = positions.Select(static p => p.UserId).Distinct().ToList();
        var personally = await db.UserPermissionOverrides.AsNoTracking()
            .Where(o => people.Contains(o.UserId) && o.ClaimType == PermissionClaimTypes.Permission && o.ClaimValue == permission)
            .Select(static o => o.UserId)
            .ToListAsync(cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var above = OrganizationTree.PathTo(hierarchy.Parents, unit).ToHashSet();
        var keepers = new HashSet<Guid>();
        foreach (var position in positions)
        {
            var grants = personally.Contains(position.UserId)
                || (roles.GetValueOrDefault(position.RoleId) is { } role && role.Grants(permission));
            if (grants && hierarchy.Parents.ContainsKey(position.OrganizationUnitId) && above.Contains(hierarchy.OrganizationOf(position.OrganizationUnitId)))
            {
                _ = keepers.Add(position.UserId);
            }
        }

        return keepers;
    }

    /// <summary>
    /// Finds the organization whose seal a document needs: the one of its unit, with its code.
    /// </summary>
    /// <param name="unitId">The unit the document is filed under.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization; or the refusal (409) while its code is not entered, before any key is read.</returns>
    public async Task<Result<SealingOrganization>> FindOrganizationAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var id = await OrganizationOfAsync(unitId, cancellationToken);
        var organization = await db.OrganizationUnits.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(static u => new { u.Name, u.Edrpou })
            .FirstAsync(cancellationToken);
        return organization.Edrpou is { } code
            ? new SealingOrganization(id, organization.Name, code)
            : Error.Conflict(Texts.T("Для організації «{0}» не вказано код ЄДРПОУ, тож кабінет не може перевірити, чия це печатка. Попросіть адміністратора вказати код у структурі організації.", organization.Name), CodeRequiredCode);
    }

    /// <summary>
    /// Whether two units belong to different organizations, so that a seal of the one says nothing for the other.
    /// </summary>
    /// <param name="fromId">The one unit.</param>
    /// <param name="toId">The other unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public async Task<bool> AreApartAsync(Guid fromId, Guid toId, CancellationToken cancellationToken)
        => fromId != toId && await OrganizationOfAsync(fromId, cancellationToken) != await OrganizationOfAsync(toId, cancellationToken);

    /// <summary>
    /// The organization of a unit.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its identifier.</returns>
    private async Task<Guid> OrganizationOfAsync(Guid unitId, CancellationToken cancellationToken)
        => (await UnitHierarchy.LoadAsync(db, catalog, cancellationToken)).OrganizationOf(unitId);
}
