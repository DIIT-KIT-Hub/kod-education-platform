using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;

/// <summary>
/// Counts the files by what became of them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="managed">The documents the user manages.</param>
internal sealed class GetSearchIndexHandler(OrganizationDbContext db, ManagedTexts managed) : IRequestHandler<GetSearchIndexQuery, Result<SearchIndexDto>>
{
    /// <inheritdoc />
    public async Task<Result<SearchIndexDto>> HandleAsync(GetSearchIndexQuery request, CancellationToken cancellationToken)
    {
        var documents = await managed.FindDocumentsAsync(cancellationToken);
        var texts = db.DocumentTexts;
        var total = await documents.CountAsync(cancellationToken);
        var counts = await documents
            .SelectMany(d => texts.Where(t => t.DocumentId == d.Id && t.FileSha256 == d.File.Sha256 && t.NextAttemptAt == null && t.ExtractorVersion >= DocumentText.CurrentVersion))
            .GroupBy(static t => t.State)
            .Select(static g => new { State = g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.State, static g => g.Count, cancellationToken);
        return new SearchIndexDto(
            counts.GetValueOrDefault(DocumentTextState.Indexed),
            Math.Max(0, total - counts.Values.Sum()),
            counts.GetValueOrDefault(DocumentTextState.NoText),
            counts.GetValueOrDefault(DocumentTextState.Unsupported),
            counts.GetValueOrDefault(DocumentTextState.Failed));
    }
}
