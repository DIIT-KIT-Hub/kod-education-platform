using ODC.Modules.People.Contracts;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Models;

namespace ODC.Modules.People.Structure.Units.Queries.UnitOptions;

/// <summary>
/// Walks the tree and keeps the units of the scope.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
/// <param name="accessScope">The administration scopes.</param>
internal sealed class UnitOptionsHandler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope) : IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOption>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOption>> HandleAsync(ListUnitOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await accessScope.GetAdministrationScopeAsync(request.Permission, cancellationToken);
        if (scope.Units is { Count: 0 })
        {
            return [];
        }

        var units = await UnitTree.LoadAsync(db, catalog, cancellationToken);
        var result = new List<UnitOption>(units.Count);
        void Walk(IReadOnlyList<UnitTreeNode> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                // Units outside the scope are skipped without indenting their descendants, so the scope's topmost
                // units have depth 0.
                var included = scope.Contains(node.Id);
                if (included)
                {
                    result.Add(new UnitOption(node.Id, node.Name, node.Code, node.Type.IsOrganization, depth));
                }

                Walk(node.Children, included ? depth + 1 : depth);
            }
        }

        Walk(UnitTree.Build(units, null, includeInactive: false), 0);
        return result;
    }
}
