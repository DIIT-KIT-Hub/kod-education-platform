using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnitTree;

/// <summary>
/// Builds the tree.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
internal sealed class GetUnitTreeHandler(OrganizationDbContext db, Catalog catalog) : IRequestHandler<GetUnitTreeQuery, Result<IReadOnlyList<UnitTreeNode>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UnitTreeNode>>> HandleAsync(GetUnitTreeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var units = await UnitTree.LoadAsync(db, catalog, cancellationToken);
        return Result<IReadOnlyList<UnitTreeNode>>.Success(UnitTree.Build(units, null, request.IncludeInactive));
    }
}
