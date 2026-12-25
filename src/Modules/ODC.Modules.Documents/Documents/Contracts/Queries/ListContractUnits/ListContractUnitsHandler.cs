using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContractUnits;

/// <summary>
/// Lists the units: those whose documents the user registers or sees whole; none for a guest.
/// </summary>
/// <param name="desk">The units one works in.</param>
/// <param name="visibility">Whether the user is a guest.</param>
internal sealed class ListContractUnitsHandler(DocumentService desk, DocumentVisibility visibility) : IRequestHandler<ListContractUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListContractUnitsQuery request, CancellationToken cancellationToken)
        => visibility.IsGuest ? [] : await desk.GetAuthorUnitsAsync(cancellationToken);
}
