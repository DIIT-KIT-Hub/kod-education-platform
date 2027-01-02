using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Has the words of one organization's scans recognized, one scan a call (scoped). <see cref="DocumentIndexer"/> marks the
/// scans; this takes one by moving its moment into the future, so several processes never read the same one and a scan whose
/// process died comes back by itself. No connection is held while a scan is read. A document's own work never waits for it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private files.</param>
/// <param name="recognizer">Reads the scans.</param>
/// <param name="options">The files of a day and the time of a scan.</param>
/// <param name="metrics">Counts the outcomes.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ScanIndexer(
    OrganizationDbContext db,
    IFileStorage storage,
    ITextRecognizer recognizer,
    IOptions<RecognitionOptions> options,
    OdcMetrics metrics,
    TimeProvider time,
    ILogger<ScanIndexer> logger)
{
    /// <summary>
    /// How many times a scan that gets no answer is sent before it is left alone until somebody asks for the index to be made
    /// anew. A service that is down or busy costs a scan nothing: this is for one that breaks whoever opens it.
    /// </summary>
    internal const int MaxAttempts = 10;

    /// <summary>
    /// How many times a scan is looked for when another process takes the one found.
    /// </summary>
    private const int MaxClaims = 5;

    /// <summary>
    /// The pause after a service that was busy, and after the first scan without an answer.
    /// </summary>
    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The longest pause between two attempts.
    /// </summary>
    private static readonly TimeSpan LongestRetry = TimeSpan.FromHours(12);

    /// <summary>
    /// What a scan is kept for beyond its own time, before another process may take it.
    /// </summary>
    private static readonly TimeSpan Reserve = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Reads one scan, that of the newest document first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether to go on with this organization; <see langword="false"/> when nothing waits, the files of the day are
    /// used up, or the service gave no answer.</returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var since = time.GetUtcNow() - TimeSpan.FromDays(1);
        if (await db.DocumentTexts.CountAsync(t => t.RecognizedAt > since, cancellationToken) >= options.Value.FilesPerDay
            || await ClaimAsync(cancellationToken) is not { } scan)
        {
            return false;
        }

        if (scan.Attempts > MaxAttempts)
        {
            // Every time it was taken, its process ended without a word.
            await GiveUpAsync(scan, cancellationToken);
            return true;
        }

        RecognitionAnswer? answer;
        try
        {
            answer = await ReadAsync(scan, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // This process stops: the scan is as it was before.
            await GiveBackAsync(scan, time.GetUtcNow(), CancellationToken.None);
            throw;
        }

        if (answer is null)
        {
            // The document was deleted or has another file: its former row is taken by nobody and goes with the next indexing.
            await GiveBackAsync(scan, time.GetUtcNow(), cancellationToken);
            return true;
        }

        switch (answer.Verdict)
        {
            case RecognitionVerdict.Recognized:
                metrics.RecordRecognition(answer.Text.Length > 0 ? "recognized" : "empty");
                await KeepAsync(scan, answer, cancellationToken);
                return true;
            case RecognitionVerdict.Refused:
                metrics.RecordRecognition("refused");
                await GiveUpAsync(scan, cancellationToken);
                return true;
            case RecognitionVerdict.Busy:
                metrics.RecordRecognition("busy");
                await GiveBackAsync(scan, time.GetUtcNow() + FirstRetry, cancellationToken);
                return false;
            default:
                metrics.RecordRecognition("unavailable");
                await PutOffAsync(scan, cancellationToken);
                return false;
        }
    }

    /// <summary>
    /// Whether a failure of a save is PostgreSQL refusing a text with too many words for its index.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsTooLong(PostgresException exception) => exception.SqlState == PostgresErrorCodes.ProgramLimitExceeded;

    /// <summary>
    /// Takes a scan: of two processes that found the same one, only one changes its moment.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scan as it is now, or <see langword="null"/> when none waits.</returns>
    private async Task<PendingScan?> ClaimAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxClaims; attempt++)
        {
            if (await FindAsync(cancellationToken) is not { } scan)
            {
                return null;
            }

            var now = time.GetUtcNow();
            DateTimeOffset? until = now + TimeSpan.FromSeconds(options.Value.TimeoutSeconds) + Reserve;
            var taken = await RowOf(scan).ExecuteUpdateAsync(
                set => set
                    .SetProperty(static t => t.RecognizeAt, until)
                    .SetProperty(static t => t.RecognitionAttempts, static t => t.RecognitionAttempts + 1)
                    .SetProperty(static t => t.RecognizedAt, now),
                cancellationToken);
            if (taken == 1)
            {
                return scan with { RecognizeAt = until, Attempts = scan.Attempts + 1 };
            }
        }

        return null;
    }

    /// <summary>
    /// Finds a scan that waits: the file of the newest document, else one that was last sent.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scan.</returns>
    private async Task<PendingScan?> FindAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var waiting = db.DocumentTexts.AsNoTracking().Where(t => t.RecognizeAt <= now);
        return await db.Documents.AsNoTracking()
                .SelectMany(d => waiting.Where(t => t.DocumentId == d.Id && t.FileSha256 == d.File.Sha256), static (d, t) => new { Document = d, Text = t })
                .OrderByDescending(static x => x.Document.CreatedAt)
                .ThenBy(static x => x.Document.Id)
                .Select(static x => new PendingScan
                {
                    DocumentId = x.Document.Id,
                    Sha256 = x.Text.FileSha256,
                    StorageKey = x.Document.File.StorageKey,
                    Size = x.Document.File.Size,
                    RecognizeAt = x.Text.RecognizeAt,
                    Attempts = x.Text.RecognitionAttempts,
                    RecognizedAt = x.Text.RecognizedAt,
                })
                .FirstOrDefaultAsync(cancellationToken)
            ?? await db.SentVersions.AsNoTracking()
                .SelectMany(v => waiting.Where(t => t.DocumentId == v.DocumentId && t.FileSha256 == v.File.Sha256), static (v, t) => new { Version = v, Text = t })
                .OrderBy(static x => x.Version.DocumentId)
                .Select(static x => new PendingScan
                {
                    DocumentId = x.Version.DocumentId,
                    Sha256 = x.Text.FileSha256,
                    StorageKey = x.Version.File.StorageKey,
                    Size = x.Version.File.Size,
                    RecognizeAt = x.Text.RecognizeAt,
                    Attempts = x.Text.RecognitionAttempts,
                    RecognizedAt = x.Text.RecognizedAt,
                })
                .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Sends a scan. A storage that does not give it is no answer either, unless the document names the file no more.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, or <see langword="null"/> when there is nothing to read any more.</returns>
    private async Task<RecognitionAnswer?> ReadAsync(PendingScan scan, CancellationToken cancellationToken)
    {
        Stream content;
        try
        {
            content = await storage.OpenReadAsync(scan.StorageKey, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (exception is FileNotFoundException && !await SearchedFiles.IsNamedAsync(db, scan.DocumentId, scan.StorageKey, cancellationToken))
            {
                return null;
            }

            LogUnavailable(scan.DocumentId, exception);
            return new RecognitionAnswer(RecognitionVerdict.Unavailable);
        }

        await using (content)
        {
            return await recognizer.RecognizeAsync(content, scan.Size, cancellationToken);
        }
    }

    /// <summary>
    /// Keeps the words of a scan, unless the little text the file has of its own says more.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="answer">The words.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task KeepAsync(PendingScan scan, RecognitionAnswer answer, CancellationToken cancellationToken)
    {
        var kept = await RowOf(scan).AsNoTracking().Select(static t => new { t.Text, t.Source, t.State }).FirstOrDefaultAsync(cancellationToken);
        if (kept is null)
        {
            // The document is gone, or its file was read anew meanwhile.
            return;
        }

        if (answer.Text.Length == 0 && kept.State == DocumentTextState.Failed)
        {
            // A damaged file the recognizer found no words in: its failure stands.
            _ = await SettleAsync(scan, static _ => { }, cancellationToken);
            return;
        }

        if (answer.Text.Length == 0 && kept.Text is null)
        {
            _ = await SettleAsync(
                scan,
                static set => set
                    .SetProperty(static t => t.State, DocumentTextState.NoText)
                    .SetProperty(static t => t.FailureCode, (string?)null),
                cancellationToken);
            return;
        }

        var own = kept.Source == DocumentTextSource.Extracted ? kept.Text?.Count(char.IsLetter) ?? 0 : 0;
        if (answer.Text.Length == 0 || answer.Text.Count(char.IsLetter) < own)
        {
            _ = await SettleAsync(scan, static _ => { }, cancellationToken);
            return;
        }

        var (text, isTruncated) = (answer.Text, answer.IsTruncated);
        while (true)
        {
            try
            {
                var now = time.GetUtcNow();
                _ = await SettleAsync(
                    scan,
                    set => set
                        .SetProperty(static t => t.State, DocumentTextState.Indexed)
                        .SetProperty(static t => t.FailureCode, (string?)null)
                        .SetProperty(static t => t.Text, text)
                        .SetProperty(static t => t.IsTruncated, isTruncated)
                        .SetProperty(static t => t.Source, DocumentTextSource.Recognized)
                        .SetProperty(static t => t.ExtractedAt, now),
                    cancellationToken);
                return;
            }
            catch (PostgresException exception) when (IsTooLong(exception) && text.Length > 1)
            {
                // As in DocumentIndexer: a text of ever new words takes more room in the index than itself.
                var half = text.Length / 2;
                half -= char.IsHighSurrogate(text[half - 1]) ? 1 : 0;
                (text, isTruncated) = (text[..half], true);
            }
        }
    }

    /// <summary>
    /// Leaves a scan alone for good; what was kept of it stays.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows changed.</returns>
    private Task<int> GiveUpAsync(PendingScan scan, CancellationToken cancellationToken)
        => SettleAsync(
            scan,
            static set => set.SetProperty(static t => t.FailureCode, static t => t.State == DocumentTextState.Failed ? t.FailureCode : TextFailureCodes.Unrecognized),
            cancellationToken);

    /// <summary>
    /// Puts off a scan without an answer, for a longer time after every attempt.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows changed.</returns>
    private Task<int> PutOffAsync(PendingScan scan, CancellationToken cancellationToken)
    {
        if (scan.Attempts >= MaxAttempts)
        {
            return GiveUpAsync(scan, cancellationToken);
        }

        DateTimeOffset? next = time.GetUtcNow() + Backoff.Doubling(FirstRetry, scan.Attempts - 1, LongestRetry);
        return RowOf(scan).ExecuteUpdateAsync(set => set.SetProperty(static t => t.RecognizeAt, next), cancellationToken);
    }

    /// <summary>
    /// Gives a scan back that was never opened: neither its attempts nor the files of the day count it.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="next">When it may be taken again.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows changed.</returns>
    private Task<int> GiveBackAsync(PendingScan scan, DateTimeOffset? next, CancellationToken cancellationToken)
        => RowOf(scan).ExecuteUpdateAsync(
            set => set
                .SetProperty(static t => t.RecognizeAt, next)
                .SetProperty(static t => t.RecognitionAttempts, scan.Attempts - 1)
                .SetProperty(static t => t.RecognizedAt, scan.RecognizedAt),
            cancellationToken);

    /// <summary>
    /// Writes the end of the work on a scan.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <param name="change">What else changes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows: none when the file was replaced or read anew meanwhile.</returns>
    private Task<int> SettleAsync(PendingScan scan, Action<UpdateSettersBuilder<DocumentText>> change, CancellationToken cancellationToken)
        => RowOf(scan).ExecuteUpdateAsync(
            set =>
            {
                change(set);
                _ = set.SetProperty(static t => t.RecognizeAt, (DateTimeOffset?)null).SetProperty(static t => t.RecognitionAttempts, 0);
            },
            cancellationToken);

    /// <summary>
    /// The row of a scan, as long as nobody else changed its moment.
    /// </summary>
    /// <param name="scan">The scan.</param>
    /// <returns>The query.</returns>
    private IQueryable<DocumentText> RowOf(PendingScan scan)
        => db.DocumentTexts.Where(t => t.DocumentId == scan.DocumentId && t.FileSha256 == scan.Sha256 && t.RecognizeAt == scan.RecognizeAt);

    /// <summary>
    /// Logs a scan the storage did not give.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The scan of document {DocumentId} could not be opened to recognize its words; it is tried again later")]
    private partial void LogUnavailable(Guid documentId, Exception exception);
}
