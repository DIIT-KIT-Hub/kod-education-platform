using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// Who keeps the rounds of acquaintance of a document: its author, whoever manages it, and whoever holds
/// <c>documents.acquaint</c> by a position whose unit holds the document's. They must see the document themselves; a guest
/// keeps none.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
internal sealed class AcquaintanceDesk(OrganizationDbContext db, DocumentService desk, DocumentVisibility visibility, IAccessScope accessScope)
{
    /// <summary>
    /// The error code of a round that asks nobody any more.
    /// </summary>
    public const string ClosedCode = "acquaintance_closed";

    /// <summary>
    /// The error code of a round whose document was annulled.
    /// </summary>
    public const string AnnulledCode = "acquaintance_annulled";

    /// <summary>
    /// The refusal for a round that is not there.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error RoundNotFound() => Error.NotFound(Texts.T("Ознайомлення не знайдено."));

    /// <summary>
    /// The refusal of a round that is closed.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Closed() => Error.Conflict(Texts.T("Це ознайомлення вже закрито."), ClosedCode);

    /// <summary>
    /// Why nobody may be asked for the acknowledgement of a round, or give it, any more: it is closed, or its document was
    /// annulled (review R9-E11).
    /// </summary>
    /// <param name="round">The round.</param>
    /// <param name="document">Its document.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static Error? RefuseEnded(AcquaintanceRound round, Document document)
    {
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(document);
        if (round.State != AcquaintanceRoundState.Open)
        {
            return Closed();
        }

        return document.AnnulledAt is null ? null : Error.Conflict(Texts.T("Документ анульовано, тому ознайомлюватися з ним більше не потрібно."), AnnulledCode);
    }

    /// <summary>
    /// Whether the user keeps the rounds of a document they see.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public async Task<bool> MayKeepAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (visibility.IsGuest)
        {
            return false;
        }

        return await desk.MayManageAsync(document, cancellationToken)
            || (await accessScope.GetUnitScopeAsync(Permissions.Documents.Acquaint, cancellationToken)).Contains(document.OrganizationUnitId);
    }

    /// <summary>
    /// Finds a document whose rounds the user keeps.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or the refusal.</returns>
    public async Task<Result<Document>> FindDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (!await desk.IsVisibleAsync(documentId, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null)
        {
            return DocumentService.NotFound();
        }

        if (!await MayKeepAsync(document, cancellationToken))
        {
            return Error.Forbidden();
        }

        return document.IsAnnex ? DocumentPackages.InPackage() : document;
    }

    /// <summary>
    /// Finds a round the user keeps, to change it.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document with the round, or the refusal.</returns>
    public async Task<Result<KeptRound>> FindRoundAsync(Guid documentId, Guid roundId, CancellationToken cancellationToken)
    {
        var document = await FindDocumentAsync(documentId, cancellationToken);
        if (!document.IsSuccess)
        {
            return document.Error;
        }

        var round = await db.AcquaintanceRounds
            .Include(static r => r.Sources)
            .FirstOrDefaultAsync(r => r.Id == roundId && r.DocumentId == documentId, cancellationToken);
        return round is null ? RoundNotFound() : new KeptRound(document.Value, round);
    }
}
