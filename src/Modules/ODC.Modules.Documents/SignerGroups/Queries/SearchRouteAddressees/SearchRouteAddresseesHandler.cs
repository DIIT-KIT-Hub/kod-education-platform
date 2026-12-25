using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;

/// <summary>
/// Finds the addressees by every word of the text, in the names shown (the role and the unit of a position together).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="organization">Why the user acts in the organization: its structure is nothing a guest asks about.</param>
internal sealed class SearchRouteAddresseesHandler(OrganizationDbContext db, Catalog catalog, OrganizationContext organization)
    : IRequestHandler<SearchRouteAddresseesQuery, IReadOnlyList<RouteAddresseeDto>>
{
    /// <summary>
    /// The most answers of a kind.
    /// </summary>
    private const int MaxOfKind = 10;

    /// <inheritdoc />
    public async Task<IReadOnlyList<RouteAddresseeDto>> HandleAsync(SearchRouteAddresseesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var words = (request.Term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (organization.Access == OrganizationAccess.Guest || words.Sum(static w => w.Length) < 2)
        {
            return [];
        }

        // An organization has at most a hundred groups, and the positions held are pairs, not people: both are matched here.
        var groups = await db.SignerGroups.AsNoTracking().OrderBy(static g => g.Name).Select(static g => new { g.Id, g.Name }).ToListAsync(cancellationToken);
        var held = await db.Members.AsNoTracking()
            .Where(static m => m.IsActive)
            .SelectMany(static m => m.Positions)
            .Where(static p => p.OrganizationUnit!.IsActive)
            .Select(static p => new { p.OrganizationUnitId, p.RoleId, Unit = p.OrganizationUnit!.Name })
            .Distinct()
            .ToListAsync(cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var positions = held
            .Where(p => roles.ContainsKey(p.RoleId))
            .Select(p => new RouteAddresseeDto(RouteSourceKind.Position, p.OrganizationUnitId, p.RoleId, $"{roles[p.RoleId].Name}, {p.Unit}"))
            .Where(p => Matches(p.Name, words))
            .OrderBy(static p => p.Name, StringComparer.CurrentCulture)
            .Take(MaxOfKind);
        List<RouteAddresseeDto> found = [.. groups.Where(g => Matches(g.Name, words)).Take(MaxOfKind).Select(static g => new RouteAddresseeDto(RouteSourceKind.Group, g.Id, null, g.Name)), .. positions];
        return found;
    }

    /// <summary>
    /// Whether a name holds every word.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="words">The words.</param>
    /// <returns>Whether it does.</returns>
    private static bool Matches(string name, string[] words) => Array.TrueForAll(words, w => name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
}
