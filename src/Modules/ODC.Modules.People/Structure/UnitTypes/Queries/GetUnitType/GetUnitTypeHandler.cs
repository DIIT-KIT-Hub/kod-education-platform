using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;

/// <summary>
/// Reads the type.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (the units of the type).</param>
internal sealed class GetUnitTypeHandler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<GetUnitTypeQuery, Result<UnitTypeItemDto>>
{
    /// <inheritdoc />
    public async Task<Result<UnitTypeItemDto>> HandleAsync(GetUnitTypeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = (await UnitTypeCatalog.ListItemsAsync(db, across, request.Id, cancellationToken)).FirstOrDefault();
        return type is null ? UnitTypeCatalog.NotFound() : type;
    }
}
