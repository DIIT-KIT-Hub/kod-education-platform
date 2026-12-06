using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnitTree;

/// <summary>
/// Builds the tree.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
internal sealed class GetUnitTreeHandler(OrganizationDbContext db, Catalog catalog) : IRequestHandler<GetUnitTreeQuery, Result<IReadOnlyList<UnitTreeNodeDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UnitTreeNodeDto>>> HandleAsync(GetUnitTreeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var units = await UnitTree.LoadAsync(db, catalog, cancellationToken);
        return Result<IReadOnlyList<UnitTreeNodeDto>>.Success(UnitTree.Build(units, null, request.IncludeInactive));
    }
}
