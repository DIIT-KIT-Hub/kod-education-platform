using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Letterheads.Services;

/// <summary>
/// Which changes beside a document change the file its letterhead is printed in.
/// </summary>
internal static class LetterheadFiles
{
    /// <summary>
    /// Has the file of a letter made anew when the link to the document it answers is added or removed and its letterhead
    /// names that document. The caller saves.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task FollowLinkAsync(OrganizationDbContext db, DocumentLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(link);
        if (link.Kind != DocumentLinkKind.AnswerTo)
        {
            return;
        }

        var document = await db.Documents.IgnoreAutoIncludes().FirstAsync(d => d.Id == link.FromId, cancellationToken);
        var requisites = await db.DocumentTypes.AsNoTracking()
            .Where(t => t.Id == document.DocumentTypeId)
            .Select(static t => t.LetterheadRequisites)
            .FirstOrDefaultAsync(cancellationToken);
        if (requisites is { HasReference: true })
        {
            document.AwaitNewFile();
        }
    }
}
