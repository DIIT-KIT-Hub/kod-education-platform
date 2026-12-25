using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Services;

/// <summary>
/// Reads documents together with their annexes (scoped) and records what happens to them: an entry per document, an annex's
/// naming its main document.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DocumentPackages(OrganizationDbContext db, IAuditLogger audit)
{
    /// <summary>
    /// The error code of an action on an annex that is made on its main document.
    /// </summary>
    public const string InPackageCode = "document_in_package";

    /// <summary>
    /// The error of an action on an annex by itself.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error InPackage() => Error.Conflict(Texts.T("Це додаток до іншого документа. Відкрийте основний документ: дія стосується їх усіх разом."), InPackageCode);

    /// <summary>
    /// Reads the whole package a document belongs to, all of it from one moment.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="query">The documents with what the caller needs of each.</param>
    /// <param name="id">The main document, an annex or a document of its own.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package, or <see langword="null"/> without such a document.</returns>
    public static Task<DocumentPackage?> ReadAsync(OrganizationDbContext db, IQueryable<Document> query, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(query);
        return ModelRules.InSnapshotAsync(
            db,
            async ct =>
            {
                var place = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => new { MainId = d.PackageId ?? d.Id }).FirstOrDefaultAsync(ct);
                if (place is null)
                {
                    return null;
                }

                var documents = await query.AsSplitQuery().Where(d => d.Id == place.MainId || d.PackageId == place.MainId).ToListAsync(ct);
                return documents.Find(d => d.Id == place.MainId) is { } main ? new DocumentPackage(main, documents.Where(d => d.Id != main.Id)) : null;
            },
            cancellationToken);
    }

    /// <summary>
    /// Reads the whole package a document belongs to (<see cref="ReadAsync"/>).
    /// </summary>
    /// <param name="query">The documents with what the caller needs of each.</param>
    /// <param name="id">The main document, an annex or a document of its own.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package, or <see langword="null"/> without such a document.</returns>
    public Task<DocumentPackage?> LoadAsync(IQueryable<Document> query, Guid id, CancellationToken cancellationToken)
        => ReadAsync(db, query, id, cancellationToken);

    /// <summary>
    /// Records an action on every document of a package; a sending goes on with the stages its conditions left out.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="package">The package.</param>
    public void Record(string action, DocumentPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        foreach (var document in package.Documents)
        {
            var skipped = action == AuditActions.DocumentSubmitted ? SkippedStageText.InTrail(document.ConditionalStages) : string.Empty;
            Record(action, package, document, $"{document.NumberInTrail}{skipped}");
        }
    }

    /// <summary>
    /// Records a decision on every document of a package, with the absent participant it was made for.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="package">The package.</param>
    /// <param name="step">Whose step was decided.</param>
    public void Record(string action, DocumentPackage package, ActingStep step)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(step);
        foreach (var document in package.Documents)
        {
            Record(action, package, document, step.Describe(document.NumberInTrail));
        }
    }

    /// <summary>
    /// Records an action on one document of a package.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="package">The package.</param>
    /// <param name="document">The document.</param>
    /// <param name="details">The details; an annex's go on with the number of its main document.</param>
    public void Record(string action, DocumentPackage package, Document document, string details)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(document);
        audit.Add(action, nameof(Document), document.Id.ToString(), document.IsAnnex ? $"{details} → {package.Main.NumberInTrail}" : details);
    }
}
