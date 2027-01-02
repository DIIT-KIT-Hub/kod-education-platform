using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Documents.Documents.Views.Services;

/// <summary>
/// Records that the current user opened a document or a file of it (scoped). The caller has checked the access. Each
/// record is one statement that bears two tabs at the same moment; the author's own are left out of the views, and so is
/// a person without a profile copy here.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger (downloads).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DocumentActivity(OrganizationDbContext db, ICurrentUser currentUser, IAuditLogger audit, TimeProvider timeProvider, ILogger<DocumentActivity> logger)
{
    /// <summary>
    /// How long the audit trail names one download of the same kind of file by the same person only once.
    /// </summary>
    public static readonly TimeSpan AuditInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a download waits for its record at most.
    /// </summary>
    private static readonly TimeSpan LongestRecord = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Records that the current user opened the card.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RecordViewAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO document_views AS v (document_id, member_id, first_viewed_at, last_viewed_at, view_count, download_count)
            SELECT d.id, m.id, {now}, {now}, 1, 0 FROM documents d JOIN members m ON m.id = {me} WHERE d.id = {documentId} AND d.author_id <> m.id
            ON CONFLICT (document_id, member_id) DO UPDATE SET
                first_viewed_at = COALESCE(v.first_viewed_at, EXCLUDED.first_viewed_at),
                last_viewed_at = EXCLUDED.last_viewed_at,
                view_count = v.view_count + 1
            """,
            cancellationToken);
    }

    /// <summary>
    /// Records that the current user got a file of the document, once it is open. A record that fails is logged and spoils
    /// no download.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="kind">Which file.</param>
    /// <returns>A task.</returns>
    public async Task RecordDownloadAsync(Guid documentId, DocumentFileKind kind)
    {
        if (currentUser.Id is not { } me)
        {
            return;
        }

        // Not the request's token: a browser that has the first bytes and leaves has got the file all the same.
        using var deadline = new CancellationTokenSource(LongestRecord);
        try
        {
            await CountDownloadAsync(documentId, me, deadline.Token);
            await AuditDownloadAsync(documentId, me, kind, deadline.Token);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or RetryLimitExceededException or TimeoutException or InvalidOperationException or OperationCanceledException)
        {
            audit.Discard();
            db.DiscardChanges();
            LogRecordFailed(logger, documentId, exception);
        }
    }

    /// <summary>
    /// The name of a file in the details of an audit entry.
    /// </summary>
    /// <param name="kind">Which file.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(DocumentFileKind kind) => kind switch
    {
        DocumentFileKind.Document => "файл документа",
        DocumentFileKind.Signature => "файл підпису",
        DocumentFileKind.AnnulledSignature => "файл анульованого підпису",
        DocumentFileKind.ImportedContainer => "оригінал імпортованого файлу",
        DocumentFileKind.EuropeanEtsiReport => "звіт ETSI про перевірку за списками довіри ЄС",
        DocumentFileKind.EuropeanPdfReport => "звіт PDF про перевірку за списками довіри ЄС",
        DocumentFileKind.LongTermCopy => "довгострокова копія",
        _ => "версія документа з анульованим підписом",
    };

    /// <summary>
    /// Logs a download whose record failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The download of a file of document {DocumentId} was not recorded")]
    private static partial void LogRecordFailed(ILogger logger, Guid documentId, Exception exception);

    /// <summary>
    /// Counts the download among the views of the document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private Task<int> CountDownloadAsync(Guid documentId, Guid me, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO document_views AS v (document_id, member_id, view_count, last_downloaded_at, download_count)
            SELECT d.id, m.id, 0, {now}, 1 FROM documents d JOIN members m ON m.id = {me} WHERE d.id = {documentId} AND d.author_id <> m.id
            ON CONFLICT (document_id, member_id) DO UPDATE SET
                last_downloaded_at = EXCLUDED.last_downloaded_at,
                download_count = v.download_count + 1
            """,
            cancellationToken);
    }

    /// <summary>
    /// Adds the entry of the download to the organization's trail unless the last hour has one of the same person, document and
    /// kind of file (read by the index of a document's entries). Two at the same moment may both write one.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="me">The current user.</param>
    /// <param name="kind">Which file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AuditDownloadAsync(Guid documentId, Guid me, DocumentFileKind kind, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().Where(d => d.Id == documentId).Select(static d => new { d.RegistrationNumber }).FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return;
        }

        var id = documentId.ToString();
        var details = $"{document.RegistrationNumber ?? Document.NoNumber}: {NameOf(kind)}";
        var since = timeProvider.GetUtcNow() - AuditInterval;
        var known = await db.AuditEntries.AsNoTracking().AnyAsync(
            e => e.EntityType == nameof(Document)
                && e.EntityId == id
                && e.OccurredAt > since
                && e.Action == AuditActions.DocumentDownloaded
                && e.UserId == me
                && e.Details == details,
            cancellationToken);
        if (!known)
        {
            audit.Add(AuditActions.DocumentDownloaded, nameof(Document), id, details);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
