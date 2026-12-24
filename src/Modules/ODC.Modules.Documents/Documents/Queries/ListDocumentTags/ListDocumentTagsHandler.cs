using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Queries.ListDocumentTags;

/// <summary>
/// Finds the tags among those the register shows the user: a tag of a document they do not see, or one its author is
/// adding while correcting it, is not suggested.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListDocumentTagsHandler(OrganizationDbContext db, DocumentVisibility visibility) : IRequestHandler<ListDocumentTagsQuery, IReadOnlyList<string>>
{
    /// <summary>
    /// How many tags are suggested at once.
    /// </summary>
    private const int MaxTags = 20;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> HandleAsync(ListDocumentTagsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var term = (request.Term ?? string.Empty).Trim();
        if (visibility.IsGuest || term.Length > DocumentTag.MaxLength)
        {
            return [];
        }

        // The pattern of a part of a text without its leading "%" is the one of its beginning.
        var pattern = SearchPattern.Containing(term)[1..];
        var visible = (await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken)).Select(static d => d.Id);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var current = db.DocumentTags.AsNoTracking()
            .Where(t => visible.Contains(t.DocumentId) && !withheld.Contains(t.DocumentId) && EF.Functions.ILike(t.Tag, pattern, SearchPattern.Escape))
            .Select(static t => t.Tag);
        var sent = db.SentVersions.AsNoTracking()
            .Where(v => visible.Contains(v.DocumentId) && withheld.Contains(v.DocumentId))
            .SelectMany(static v => v.Tags)
            .Where(t => EF.Functions.ILike(t.Tag, pattern, SearchPattern.Escape))
            .Select(static t => t.Tag);
        return await current.Concat(sent)
            .GroupBy(static t => t)
            .OrderByDescending(static g => g.Count())
            .ThenBy(static g => g.Key)
            .Select(static g => g.Key)
            .Take(MaxTags)
            .ToListAsync(cancellationToken);
    }
}
