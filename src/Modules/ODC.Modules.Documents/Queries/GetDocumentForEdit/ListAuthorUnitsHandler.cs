using ODC.Modules.Documents.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Models;

namespace ODC.Modules.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Lists the author's units.
/// </summary>
/// <param name="desk">The shared document rules.</param>
internal sealed class ListAuthorUnitsHandler(DocumentService desk) : IRequestHandler<ListAuthorUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListAuthorUnitsQuery request, CancellationToken cancellationToken) => desk.GetAuthorUnitsAsync(cancellationToken);
}
