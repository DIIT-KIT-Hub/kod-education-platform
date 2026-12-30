using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnit;

/// <summary>
/// Reads the unit.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The administration scopes.</param>
internal sealed class GetUnitHandler(OrganizationDbContext db, Catalog catalog, ICurrentUser currentUser, IAccessScope accessScope) : IRequestHandler<GetUnitQuery, Result<UnitDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<UnitDetailsDto>> HandleAsync(GetUnitQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var units = await UnitTree.LoadAsync(db, catalog, cancellationToken);
        var unit = units.Find(u => u.Id == id);
        if (unit is null)
        {
            return UnitTree.NotFound();
        }

        var byId = units.ToDictionary(static u => u.Id);
        var parents = units.ToDictionary(static u => u.Id, static u => u.ParentId);
        var organizations = units.Where(static u => u.Type.IsOrganization).Select(static u => u.Id).ToHashSet();
        var path = OrganizationTree.PathTo(parents, id)
            .Select(pid => new UnitRefDto(pid, byId[pid].Name))
            .ToList();
        var organization = byId[OrganizationTree.OrganizationOf(parents, organizations, id)];
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Structure.Manage, cancellationToken);

        var canManage = currentUser.Has(Permissions.Structure.Manage) && scope.Contains(id);

        return new UnitDetailsDto(
            unit.Id,
            unit.Code,
            unit.Name,
            unit.ShortName,
            unit.Type,
            unit.IsActive,
            unit.ParentId,
            unit.SortOrder,
            path,
            new UnitRefDto(organization.Id, organization.Name),
            UnitTree.Build(units, id, includeInactive: canManage),
            unit.StaffCount,
            canManage,
            Revisions.Of(unit.Version),
            unit.Edrpou);
    }
}
