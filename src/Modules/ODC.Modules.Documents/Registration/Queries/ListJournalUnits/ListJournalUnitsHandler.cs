using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalUnits;

/// <summary>
/// Reads the active units of the organization's database: the journals belong to all of it.
/// </summary>
/// <param name="desk">The tree of the units.</param>
internal sealed class ListJournalUnitsHandler(RegistrationDesk desk) : IRequestHandler<ListJournalUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListJournalUnitsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ListUnitsAsync(static _ => true, cancellationToken);
    }
}
