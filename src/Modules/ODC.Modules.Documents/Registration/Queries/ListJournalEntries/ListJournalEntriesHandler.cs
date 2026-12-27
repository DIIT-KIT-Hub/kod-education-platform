using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalEntries;

/// <summary>
/// Reads the page of a book the user may read.
/// </summary>
/// <param name="journals">Whose books the user reads.</param>
/// <param name="book">Reads the book.</param>
internal sealed class ListJournalEntriesHandler(RegistrationJournalDesk journals, JournalBook book) : IRequestHandler<ListJournalEntriesQuery, Result<PagedResult<JournalEntryDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<JournalEntryDto>>> HandleAsync(ListJournalEntriesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readable = await journals.GetReadableAsync(cancellationToken);
        if (!readable.Exists(j => j.Id == request.JournalId))
        {
            return RegistrationJournalDesk.NotFound();
        }

        var filter = request.Filter;
        var lines = await book.FindAsync(request.JournalId, new JournalBookFilter(filter.From, filter.To, filter.Correspondent, filter.Search, filter.Descending ?? true), cancellationToken);
        var sorted = await book.SortAsync(lines, filter, cancellationToken);
        var page = await sorted.ToPagedResultAsync(filter, cancellationToken);
        return new PagedResult<JournalEntryDto>(await book.ReadAsync(page.Items, cancellationToken), page.Page, page.PageSize, page.TotalCount);
    }
}
