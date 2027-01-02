using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Brings the texts of one organization in line with its documents (scoped): the text of a file no version shown to anybody
/// has goes away, and the files without a text are read, the newest documents first. What is to be done is found by comparing
/// the digests, so nothing has to be told to it: a restored database or an imported one heals by itself. A file that looks
/// like a scan is marked for the recognition of its words, which is work of its own (<see cref="ScanIndexer"/>). One server
/// works on an organization at a time (an advisory lock of its database).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private files.</param>
/// <param name="extraction">Reads the texts.</param>
/// <param name="options">The size of a batch and the pauses.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DocumentIndexer(
    OrganizationDbContext db,
    IFileStorage storage,
    TextExtraction extraction,
    IOptions<SearchOptions> options,
    TimeProvider time,
    ILogger<DocumentIndexer> logger)
{
    /// <summary>
    /// How many times a file the storage does not give is tried before it is left alone until somebody asks for the
    /// index to be made anew.
    /// </summary>
    internal const int MaxAttempts = 10;

    /// <summary>
    /// The advisory lock of the work ("ODC_TEXT").
    /// </summary>
    private const long LockKey = 0x4F44_435F_5445_5854;

    /// <summary>
    /// The pause after the first failure of the storage.
    /// </summary>
    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The longest pause between two attempts.
    /// </summary>
    private static readonly TimeSpan LongestRetry = TimeSpan.FromHours(12);

    /// <summary>
    /// Works through one batch.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were dealt with; <see langword="null"/> when another server works on this organization.</returns>
    public async Task<int?> RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                return null;
            }

            try
            {
                await RemoveStaleAsync(cancellationToken);
                var pending = await FindPendingAsync(options.Value.BatchSize, cancellationToken);
                foreach (var file in pending)
                {
                    var started = time.GetTimestamp();
                    var text = await extraction.ExtractAsync(file.FileName, ct => OpenAsync(file, ct), cancellationToken);
                    if (text.FailureCode != TextFailureCodes.Gone)
                    {
                        await SaveAsync(file, text, cancellationToken);
                    }

                    // As long a rest as the work took: a mass import is indexed at half the pace instead of slowing everybody.
                    var pause = TimeSpan.FromTicks(Math.Min(time.GetElapsedTime(started).Ticks, options.Value.LongestPause.Ticks));
                    if (pause > TimeSpan.Zero)
                    {
                        await Task.Delay(pause, time, cancellationToken);
                    }
                }

                return pending.Count;
            }
            finally
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Logs a text PostgreSQL could not take whole.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="documentId">The document.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "The text of document {DocumentId} is too long for the index; a shorter part is kept")]
    private static partial void LogShortened(ILogger logger, Guid documentId);

    /// <summary>
    /// Logs a file that went away before its turn came.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="documentId">The document.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Document {DocumentId} was deleted or given another file before the former one was read")]
    private static partial void LogGone(ILogger logger, Guid documentId);

    /// <summary>
    /// Opens a file. One that is gone because its document was deleted or has another file by now is passed over: nothing is
    /// kept of it, and the next round finds the file the document has.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its content, open for reading.</returns>
    /// <exception cref="TextExtractionException">When the document names the file no more.</exception>
    private async Task<Stream> OpenAsync(PendingText file, CancellationToken cancellationToken)
    {
        try
        {
            return await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        }
        catch (FileNotFoundException exception)
        {
            if (await SearchedFiles.IsNamedAsync(db, file.DocumentId, file.StorageKey, cancellationToken))
            {
                throw;
            }

            LogGone(logger, file.DocumentId);
            throw new TextExtractionException("The document names the file no more.", exception) { Code = TextFailureCodes.Gone };
        }
    }

    /// <summary>
    /// Deletes the texts of files that are neither the file of their document nor the one last sent.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when they are gone.</returns>
    private async Task RemoveStaleAsync(CancellationToken cancellationToken)
    {
        var documents = db.Documents;
        _ = await db.DocumentTexts
            .Where(t => !documents.Any(d => d.Id == t.DocumentId && (d.File.Sha256 == t.FileSha256 || d.SentVersion!.File.Sha256 == t.FileSha256)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Finds the files to read: those without a text of the current version of the extraction, unless they wait for another
    /// attempt.
    /// </summary>
    /// <param name="count">The most files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files, those of the newest documents first; the files last sent after them.</returns>
    private async Task<List<PendingText>> FindPendingAsync(int count, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var texts = db.DocumentTexts;
        var pending = await db.Documents.AsNoTracking()
            .Where(d => !texts.Any(t => t.DocumentId == d.Id && t.FileSha256 == d.File.Sha256
                && ((t.NextAttemptAt == null && t.ExtractorVersion >= DocumentText.CurrentVersion) || t.NextAttemptAt > now)))
            .OrderByDescending(static d => d.CreatedAt)
            .ThenBy(static d => d.Id)
            .Select(d => new PendingText
            {
                DocumentId = d.Id,
                Sha256 = d.File.Sha256,
                StorageKey = d.File.StorageKey,
                FileName = d.File.FileName,
                Attempts = texts.Where(t => t.DocumentId == d.Id && t.FileSha256 == d.File.Sha256).Select(static t => t.Attempts).FirstOrDefault(),
            })
            .Take(count)
            .ToListAsync(cancellationToken);
        if (pending.Count < count)
        {
            pending.AddRange(await db.SentVersions.AsNoTracking()
                .Where(v => !texts.Any(t => t.DocumentId == v.DocumentId && t.FileSha256 == v.File.Sha256
                    && ((t.NextAttemptAt == null && t.ExtractorVersion >= DocumentText.CurrentVersion) || t.NextAttemptAt > now)))
                .OrderBy(static v => v.DocumentId)
                .Select(v => new PendingText
                {
                    DocumentId = v.DocumentId,
                    Sha256 = v.File.Sha256,
                    StorageKey = v.File.StorageKey,
                    FileName = v.File.FileName,
                    Attempts = texts.Where(t => t.DocumentId == v.DocumentId && t.FileSha256 == v.File.Sha256).Select(static t => t.Attempts).FirstOrDefault(),
                })
                .Take(count - pending.Count)
                .ToListAsync(cancellationToken));
        }

        // The version last sent often has the very file of the document: once is enough.
        return [.. pending.DistinctBy(static p => (p.DocumentId, p.Sha256))];
    }

    /// <summary>
    /// Keeps what was read. A document deleted or given another file meanwhile is passed over: the statement writes the row
    /// only for a file the document still names, and holds the document against a deletion until the row is there.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="extracted">What was read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the row is written.</returns>
    private async Task SaveAsync(PendingText file, ExtractedText extracted, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                _ = await (extracted.FailureCode == TextFailureCodes.Storage ? PutOffAsync(file, cancellationToken) : WriteAsync(file, extracted, cancellationToken));
                return;
            }
            catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.ProgramLimitExceeded && extracted.Text is { Length: > 1 })
            {
                // A tsvector holds at most a megabyte of words and their places: a text of ever new words takes more than itself.
                LogShortened(logger, file.DocumentId);
                var half = extracted.Text.Length / 2;
                half -= char.IsHighSurrogate(extracted.Text[half - 1]) ? 1 : 0;
                extracted = extracted with { Text = extracted.Text[..half], IsTruncated = true };
            }
        }
    }

    /// <summary>
    /// Writes the text of a file in place of what was kept of it. Words recognized before stay until the scan is read again:
    /// the row is of the very same file, whose own text is no better than it was.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="extracted">What was read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows; none when the document names the file no more.</returns>
    private Task<int> WriteAsync(PendingText file, ExtractedText extracted, CancellationToken cancellationToken)
    {
        var state = extracted.State.ToString();
        var now = time.GetUtcNow();
        var source = nameof(DocumentTextSource.Extracted);
        var recognized = nameof(DocumentTextSource.Recognized);
        DateTimeOffset? recognizeAt = Scans.IsScan(file.FileName, extracted) ? now : null;
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO document_texts AS kept (document_id, file_sha256, state, failure_code, text, is_truncated, extracted_at, extractor_version, attempts, next_attempt_at, source, recognize_at, recognition_attempts)
            SELECT d.id, {file.Sha256}, {state}, {extracted.FailureCode}::text, {extracted.Text}::text, {extracted.IsTruncated}, {now}, {DocumentText.CurrentVersion}, 0, NULL, {source}, {recognizeAt}::timestamptz, 0
            FROM documents AS d
            WHERE d.id = {file.DocumentId}
                AND (d.file_sha256 = {file.Sha256} OR EXISTS (SELECT 1 FROM document_sent_versions AS v WHERE v.document_id = d.id AND v.file_sha256 = {file.Sha256}))
            FOR KEY SHARE OF d
            ON CONFLICT (document_id, file_sha256) DO UPDATE
            SET state = CASE WHEN kept.source = {recognized} AND EXCLUDED.recognize_at IS NOT NULL THEN kept.state ELSE EXCLUDED.state END,
                failure_code = CASE WHEN kept.source = {recognized} AND EXCLUDED.recognize_at IS NOT NULL THEN kept.failure_code ELSE EXCLUDED.failure_code END,
                text = CASE WHEN kept.source = {recognized} AND EXCLUDED.recognize_at IS NOT NULL THEN kept.text ELSE EXCLUDED.text END,
                is_truncated = CASE WHEN kept.source = {recognized} AND EXCLUDED.recognize_at IS NOT NULL THEN kept.is_truncated ELSE EXCLUDED.is_truncated END,
                source = CASE WHEN kept.source = {recognized} AND EXCLUDED.recognize_at IS NOT NULL THEN kept.source ELSE EXCLUDED.source END,
                extracted_at = EXCLUDED.extracted_at, extractor_version = EXCLUDED.extractor_version, attempts = 0, next_attempt_at = NULL,
                recognize_at = EXCLUDED.recognize_at, recognition_attempts = 0, recognized_pages = 0
            """,
            cancellationToken);
    }

    /// <summary>
    /// Puts off a file the storage did not give, for a longer time after every attempt. A text read before stays.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows; none when the document names the file no more.</returns>
    private Task<int> PutOffAsync(PendingText file, CancellationToken cancellationToken)
    {
        var state = nameof(DocumentTextState.Failed);
        var now = time.GetUtcNow();
        var attempts = file.Attempts + 1;
        DateTimeOffset? next = attempts < MaxAttempts ? now + Backoff.Doubling(FirstRetry, attempts - 1, LongestRetry) : null;
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO document_texts (document_id, file_sha256, state, failure_code, text, is_truncated, extracted_at, extractor_version, attempts, next_attempt_at)
            SELECT d.id, {file.Sha256}, {state}, {TextFailureCodes.Storage}, NULL, FALSE, {now}, {DocumentText.CurrentVersion}, {attempts}, {next}::timestamptz
            FROM documents AS d
            WHERE d.id = {file.DocumentId}
                AND (d.file_sha256 = {file.Sha256} OR EXISTS (SELECT 1 FROM document_sent_versions AS v WHERE v.document_id = d.id AND v.file_sha256 = {file.Sha256}))
            FOR KEY SHARE OF d
            ON CONFLICT (document_id, file_sha256) DO UPDATE
            SET extractor_version = EXCLUDED.extractor_version, attempts = EXCLUDED.attempts, next_attempt_at = EXCLUDED.next_attempt_at
            """,
            cancellationToken);
    }
}
