using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// Finds how a document came into the cabinet for whoever may see the document.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The document rules.</param>
internal sealed class DocumentImports(OrganizationDbContext db, DocumentService desk)
{
    /// <summary>
    /// The refusal for a document made in the cabinet.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotImported() => Error.NotFound(Texts.T("Цей документ не імпортовано."));

    /// <summary>
    /// Finds the import of a document; that of an annex is its main document's.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="isTracked">Whether the import is going to be changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The import with its signatures and the reports about them; not found also for a document the person does not see.</returns>
    public async Task<Result<DocumentImport>> FindAsync(Guid documentId, bool isTracked, CancellationToken cancellationToken)
    {
        if (!await desk.IsVisibleAsync(documentId, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var mainId = await db.Documents.AsNoTracking().Where(d => d.Id == documentId).Select(static d => d.PackageId ?? d.Id).FirstAsync(cancellationToken);
        var imports = isTracked ? db.DocumentImports : db.DocumentImports.AsNoTracking();
        var whole = imports.Include(static i => i.Signatures).Include(static i => i.EuropeanReports).Include(static i => i.ImportedBy);
        return await db.FirstOrDefaultSplitAsync(whole, i => i.DocumentId == mainId, cancellationToken) is { } import
            ? import
            : NotImported();
    }
}
