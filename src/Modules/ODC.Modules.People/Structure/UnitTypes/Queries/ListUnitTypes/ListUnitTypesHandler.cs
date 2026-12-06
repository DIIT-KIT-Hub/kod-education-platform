using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;

/// <summary>
/// Reads the types; seeded names are shown in the user's language.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (the units of the type).</param>
internal sealed class ListUnitTypesHandler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<ListUnitTypesQuery, Result<IReadOnlyList<UnitTypeItem>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UnitTypeItem>>> HandleAsync(ListUnitTypesQuery request, CancellationToken cancellationToken)
    {
        var types = await UnitTypeCatalog.ItemsAsync(db, across, null, cancellationToken);
        return Result<IReadOnlyList<UnitTypeItem>>.Success([.. types.Select(static t => t with { Name = StoredText.Display(t.Name), Description = StoredText.Display(t.Description) })]);
    }
}
