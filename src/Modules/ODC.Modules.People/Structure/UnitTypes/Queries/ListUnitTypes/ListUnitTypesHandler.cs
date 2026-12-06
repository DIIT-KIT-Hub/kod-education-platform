using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;

/// <summary>
/// Reads the types; seeded names are shown in the user's language.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (the units of the type).</param>
internal sealed class ListUnitTypesHandler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<ListUnitTypesQuery, Result<IReadOnlyList<UnitTypeItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UnitTypeItemDto>>> HandleAsync(ListUnitTypesQuery request, CancellationToken cancellationToken)
    {
        var types = await UnitTypeCatalog.ListItemsAsync(db, across, null, cancellationToken);
        return Result<IReadOnlyList<UnitTypeItemDto>>.Success([.. types.Select(static t => t with { Name = StoredText.Display(t.Name), Description = StoredText.Display(t.Description) })]);
    }
}
