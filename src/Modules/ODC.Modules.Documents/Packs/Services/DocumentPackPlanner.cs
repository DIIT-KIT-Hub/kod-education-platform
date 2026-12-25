using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Persistence;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// Compares a pack with what the organization has: the preview shows the plan and the installation carries it out, so both
/// decide alike.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="routes">The shared rules of the saved routes.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentPackPlanner(
    OrganizationDbContext db,
    OrganizationContext organization,
    Catalog catalog,
    SavedRouteService routes,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The distance between the places of two types in the lists, so another one fits in between.
    /// </summary>
    private const int SortStep = 10;

    /// <summary>
    /// Gets the Kyiv day of the clock.
    /// </summary>
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone).DateTime);

    /// <summary>
    /// The error of a pack the cabinet does not offer.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Набір видів документів не знайдено."));

    /// <summary>
    /// Compares a pack with the types and the base routes of the organization.
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The plan.</returns>
    public async Task<DocumentPackPlan> PlanAsync(DocumentPack pack, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var packId = pack.Id;
        var installed = await db.InstalledDocumentPacks.AsNoTracking().Where(p => p.PackId == packId).ToListAsync(cancellationToken);
        var created = installed.SelectMany(static p => p.Types).Select(static t => t.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = await db.DocumentTypes.AsNoTracking()
            .Select(static t => new ExistingType(t.Id, t.Code, t.Name, t.NumberTemplate, t.HasOwnNumbers))
            .ToListAsync(cancellationToken);
        var types = pack.Types.Select((type, index) =>
        {
            var (state, id) = Compare(type, existing, created);
            return new PlannedPackType(type, pack.FirstSortOrder + (index * SortStep), state, id);
        }).ToList();
        var route = await PlanRouteAsync(pack.Route, [.. installed.Select(static p => p.RouteId).OfType<Guid>()], cancellationToken);
        return new DocumentPackPlan(pack, types, route, existing.Count);
    }

    /// <summary>
    /// Compares a type of a pack with those of the organization: by the code first, since a type keeps it whatever its name
    /// becomes.
    /// </summary>
    /// <param name="type">The type of the pack.</param>
    /// <param name="existing">The types of the organization.</param>
    /// <param name="created">The codes the pack created before.</param>
    /// <returns>What installing does with it, and the type that stands in its place.</returns>
    private static (DocumentPackItemState State, Guid? ExistingId) Compare(DocumentPackType type, List<ExistingType> existing, HashSet<string> created)
    {
        if (existing.Find(t => string.Equals(t.Code, type.Code, StringComparison.OrdinalIgnoreCase)) is { } same)
        {
            return (DocumentPackItemState.Exists, same.Id);
        }

        if (existing.Find(t => string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)) is { } namesake)
        {
            return (DocumentPackItemState.NameTaken, namesake.Id);
        }

        var numbers = NumberTemplates.Resolve(type.NumberTemplate, type.Code);
        var ownNumbers = type.NumberSuffix is not null;
        if (existing.Find(t => (t.HasOwnNumbers || ownNumbers) && NumberTemplates.Resolve(t.NumberTemplate, t.Code) == numbers) is { } alike)
        {
            return (DocumentPackItemState.NumberTaken, alike.Id);
        }

        return (created.Contains(type.Code) ? DocumentPackItemState.Removed : DocumentPackItemState.New, null);
    }

    /// <summary>
    /// Compares the route of a pack with the base routes of the organization and finds the positions of its steps.
    /// </summary>
    /// <param name="route">The route of the pack.</param>
    /// <param name="created">The routes the pack created before.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The planned route.</returns>
    private async Task<PlannedPackRoute> PlanRouteAsync(DocumentPackRoute route, List<Guid> created, CancellationToken cancellationToken)
    {
        var shared = db.SavedRoutes.AsNoTracking().Where(static r => r.IsShared);
        var standing = await shared.Where(r => created.Contains(r.Id)).Select(static r => (Guid?)r.Id).FirstOrDefaultAsync(cancellationToken);
        if (standing is not null)
        {
            return new PlannedPackRoute(route, DocumentPackItemState.Exists, standing, []);
        }

        var name = route.Name;
        if (await shared.AnyAsync(r => r.Name == name, cancellationToken))
        {
            return new PlannedPackRoute(route, DocumentPackItemState.NameTaken, null, []);
        }

        if (!routes.MayShare)
        {
            return new PlannedPackRoute(route, DocumentPackItemState.NotAllowed, null, []);
        }

        if (await shared.CountAsync(cancellationToken) >= SavedRoute.MaxShared)
        {
            return new PlannedPackRoute(route, DocumentPackItemState.LimitReached, null, []);
        }

        var stages = await AddressAsync(route.Steps, cancellationToken);
        if (stages.Count < route.Steps.Count)
        {
            return new PlannedPackRoute(route, DocumentPackItemState.PositionsMissing, null, []);
        }

        return new PlannedPackRoute(route, created.Count > 0 ? DocumentPackItemState.Removed : DocumentPackItemState.New, null, stages);
    }

    /// <summary>
    /// Addresses the steps to the positions of this organization: the one in its root unit, else the only unit where
    /// somebody who may act holds the role.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stages; fewer than the steps when a position is not to be found.</returns>
    private async Task<List<RouteStage>> AddressAsync(IReadOnlyList<DocumentPackStep> steps, CancellationToken cancellationToken)
    {
        var root = organization.Require().Id;
        var units = await FindOwnUnitsAsync(root, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var stages = new List<RouteStage>();
        foreach (var step in steps)
        {
            if (roles.Values.FirstOrDefault(r => r.Code == step.RoleCode) is not { } role)
            {
                break;
            }

            var roleId = role.Id;
            var able = await db.GetMembersWithAsync(catalog, DocumentService.PermissionOf(step.Role), cancellationToken);
            var held = await able.SelectMany(static m => m.Positions)
                .Where(p => p.RoleId == roleId && units.Contains(p.OrganizationUnitId))
                .Select(static p => p.OrganizationUnitId)
                .Distinct()
                .ToListAsync(cancellationToken);
            if (held.Count == 0 || (held.Count > 1 && !held.Contains(root)))
            {
                break;
            }

            var unit = held.Contains(root) ? root : held[0];
            stages.Add(new RouteStage([new RouteParticipant(Guid.Empty, step.Role, new RouteAddress(RouteSourceKind.Position, unit, roleId, role.Name))]));
        }

        return stages;
    }

    /// <summary>
    /// The active units of the organization itself, without the organizations inside it: their positions are not its own.
    /// </summary>
    /// <param name="root">The root unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private async Task<List<Guid>> FindOwnUnitsAsync(Guid root, CancellationToken cancellationToken)
    {
        var organizations = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var children = (await db.OrganizationUnits.AsNoTracking()
                .Where(u => u.IsActive && u.ParentId != null && !organizations.Contains(u.TypeId))
                .Select(static u => new { u.Id, ParentId = u.ParentId!.Value })
                .ToListAsync(cancellationToken))
            .ToLookup(static u => u.ParentId, static u => u.Id);
        var own = new List<Guid> { root };
        for (var index = 0; index < own.Count; index++)
        {
            own.AddRange(children[own[index]]);
        }

        return own;
    }

    /// <summary>
    /// What a type of the organization is compared by.
    /// </summary>
    /// <param name="Id">The type.</param>
    /// <param name="Code">Its code.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="NumberTemplate">The template of its numbers.</param>
    /// <param name="HasOwnNumbers">Whether it counts on its own.</param>
    private sealed record ExistingType(Guid Id, string Code, string Name, string NumberTemplate, bool HasOwnNumbers);
}
