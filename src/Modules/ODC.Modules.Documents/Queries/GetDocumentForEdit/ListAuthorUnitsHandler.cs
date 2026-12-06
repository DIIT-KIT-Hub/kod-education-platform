using ODC.Platform.Messaging;
using ODC.SharedKernel.Models;

namespace ODC.Modules.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Lists the author's units.
/// </summary>
/// <param name="desk">The shared document rules.</param>
internal sealed class ListAuthorUnitsHandler(DocumentDesk desk) : IRequestHandler<ListAuthorUnitsQuery, IReadOnlyList<UnitOption>>
{
    /// <inheritdoc />
    public Task<IReadOnlyList<UnitOption>> HandleAsync(ListAuthorUnitsQuery request, CancellationToken cancellationToken) => desk.GetAuthorUnitsAsync(cancellationToken);
}
