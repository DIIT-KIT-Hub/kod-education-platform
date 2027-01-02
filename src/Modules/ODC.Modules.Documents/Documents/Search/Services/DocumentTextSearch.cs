using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Dtos;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Searches the texts of the documents a person sees (scoped). Every match is a file they are shown: the text must have the
/// digest of the document's file, or of the one last sent while the author corrects the document, so a word only the other
/// version holds finds nothing and no piece of it is ever read.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class DocumentTextSearch(OrganizationDbContext db)
{
    /// <summary>
    /// How many texts are read into memory at once to cut the pieces out of them.
    /// </summary>
    private const int TextsAtOnce = 10;

    /// <summary>
    /// The texts that hold everything searched. One that holds the words just as they were typed ranks higher than one with
    /// other forms of them.
    /// </summary>
    /// <param name="visible">The documents the user sees, annexes among them.</param>
    /// <param name="withheld">The documents shown as they were last sent.</param>
    /// <param name="terms">What is searched.</param>
    /// <param name="ownRows">Whether annexes have rows of their own; else an annex is found through its main document.</param>
    /// <returns>The query.</returns>
    public IQueryable<TextMatch> Find(IQueryable<Document> visible, IQueryable<Guid> withheld, SearchTerms terms, bool ownRows)
    {
        ArgumentNullException.ThrowIfNull(visible);
        ArgumentNullException.ThrowIfNull(withheld);
        ArgumentNullException.ThrowIfNull(terms);
        var query = terms.Query;
        var exactQuery = terms.ExactQuery;
        var texts = db.DocumentTexts.AsNoTracking()
            .Where(t => EF.Property<NpgsqlTsVector>(t, DocumentTextConfiguration.ContentProperty).Matches(EF.Functions.ToTsQuery(DocumentTextConfiguration.Language, query)));

        // The second rank costs another reading of the text's words, so it is asked for only when there are other forms.
        var ranked = exactQuery is null
            ? texts.Select(t => new
            {
                t.DocumentId,
                t.FileSha256,
                Rank = EF.Property<NpgsqlTsVector>(t, DocumentTextConfiguration.ContentProperty).Rank(EF.Functions.ToTsQuery(DocumentTextConfiguration.Language, query)),
            })
            : texts.Select(t => new
            {
                t.DocumentId,
                t.FileSha256,
                Rank = EF.Property<NpgsqlTsVector>(t, DocumentTextConfiguration.ContentProperty).Rank(EF.Functions.ToTsQuery(DocumentTextConfiguration.Language, query))
                    + EF.Property<NpgsqlTsVector>(t, DocumentTextConfiguration.ContentProperty).Rank(EF.Functions.ToTsQuery(DocumentTextConfiguration.Language, exactQuery)),
            });
        return visible.SelectMany(
            d => ranked.Where(t => t.DocumentId == d.Id
                && ((t.FileSha256 == d.File.Sha256 && !withheld.Contains(d.Id)) || (t.FileSha256 == d.SentVersion!.File.Sha256 && withheld.Contains(d.Id)))),
            (d, t) => new TextMatch
            {
                DocumentId = d.Id,
                PackageId = d.PackageId,
                RowId = ownRows ? d.Id : d.PackageId ?? d.Id,
                FileSha256 = t.FileSha256,
                Order = d.PackageOrder,
                Number = d.RegistrationNumber,
                Rank = t.Rank,
            });
    }

    /// <summary>
    /// Shows where the words stand in the texts behind the rows of a page: in the document's own text, else in that of its
    /// first annex that holds them.
    /// </summary>
    /// <param name="matches">The matches of the search.</param>
    /// <param name="terms">What is searched.</param>
    /// <param name="rowIds">The documents of the page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pieces of the documents found by their text.</returns>
    public async Task<IReadOnlyDictionary<Guid, DocumentSnippetDto>> ReadSnippetsAsync(
        IQueryable<TextMatch> matches,
        SearchTerms terms,
        IReadOnlyCollection<Guid> rowIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var found = await matches
            .Where(m => rowIds.Contains(m.RowId))
            .Select(static m => new { m.RowId, m.DocumentId, m.FileSha256, m.Order, m.Number })
            .ToListAsync(cancellationToken);
        var chosen = found
            .GroupBy(static m => m.RowId)
            .Select(static g => g.OrderByDescending(static m => m.DocumentId == m.RowId).ThenBy(static m => m.Order).ThenBy(static m => m.DocumentId).First());
        var snippets = new Dictionary<Guid, DocumentSnippetDto>();
        foreach (var part in chosen.Chunk(TextsAtOnce))
        {
            var ids = part.Select(static m => m.DocumentId).ToList();
            var digests = part.Select(static m => m.FileSha256).ToList();
            var texts = await db.DocumentTexts.AsNoTracking()
                .Where(t => ids.Contains(t.DocumentId) && digests.Contains(t.FileSha256))
                .Select(static t => new { t.DocumentId, t.FileSha256, t.Text, t.Source })
                .ToListAsync(cancellationToken);
            foreach (var match in part)
            {
                // Two documents may have one file: the text is taken by the document and the digest together.
                var kept = texts.Find(t => t.DocumentId == match.DocumentId && t.FileSha256 == match.FileSha256);
                if (kept?.Text is { } text && SnippetText.Cut(text, terms) is { } snippet)
                {
                    var isAnnex = match.DocumentId != match.RowId;
                    snippets[match.RowId] = new DocumentSnippetDto(snippet, isAnnex ? match.DocumentId : null, isAnnex ? match.Number : null, kept.Source == DocumentTextSource.Recognized);
                }
            }
        }

        return snippets;
    }

    /// <summary>
    /// Tells whether the text of a document's file can be searched.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="sha256">The digest of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, and whether only the beginning of the text is kept.</returns>
    public async Task<(DocumentTextStatus Status, bool IsTruncated)> GetStatusAsync(Guid documentId, string sha256, CancellationToken cancellationToken)
    {
        var text = await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == documentId && t.FileSha256 == sha256)
            .Select(static t => new { t.State, t.IsTruncated, t.NextAttemptAt })
            .FirstOrDefaultAsync(cancellationToken);
        return text switch
        {
            null => (DocumentTextStatus.Pending, false),
            { State: DocumentTextState.Indexed } => (DocumentTextStatus.Indexed, text.IsTruncated),
            { State: DocumentTextState.NoText } => (DocumentTextStatus.NoText, false),
            { State: DocumentTextState.Unsupported } => (DocumentTextStatus.Unsupported, false),
            { NextAttemptAt: not null } => (DocumentTextStatus.Pending, false),
            _ => (DocumentTextStatus.Failed, false),
        };
    }
}
