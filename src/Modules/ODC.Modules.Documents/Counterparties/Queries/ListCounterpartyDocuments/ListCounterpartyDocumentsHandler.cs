using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyDocuments;

/// <summary>
/// Asks the register, which alone decides which documents a person sees and in which version.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">The list of the register.</param>
internal sealed class ListCounterpartyDocumentsHandler(OrganizationDbContext db, IRequestHandler<ListDocumentsQuery, Result<PagedResult<DocumentListItemDto>>> register) : IRequestHandler<ListCounterpartyDocumentsQuery, Result<PagedResult<DocumentListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<DocumentListItemDto>>> HandleAsync(ListCounterpartyDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.Counterparties.AnyAsync(c => c.Id == request.Id, cancellationToken))
        {
            return CounterpartyDesk.NotFound();
        }

        var filter = new ListDocumentsQuery
        {
            CounterpartyId = request.Id,
            Scope = request.Archive ? DocumentScope.Archive : null,
            Page = request.Paging.Page,
            PageSize = request.Paging.PageSize,
            Search = request.Paging.Search,
            SortBy = request.Paging.SortBy,
            Descending = request.Paging.Descending,
        };
        return await register.HandleAsync(filter, cancellationToken);
    }
}
