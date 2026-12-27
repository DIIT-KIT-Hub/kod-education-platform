using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Reads the stored files of filed documents again (scoped), compares them with what was registered and works out until when
/// their signatures can be verified. One server works on an organization at a time (an advisory lock of its database).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private files.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">The interval and the size of a batch.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DocumentIntegrity(
    OrganizationDbContext db,
    IFileStorage storage,
    IAuditLogger audit,
    IOptions<LongTermOptions> options,
    TimeProvider time,
    ILogger<DocumentIntegrity> logger)
{
    /// <summary>
    /// The advisory lock of the work ("ODC_INTG").
    /// </summary>
    private const long LockKey = 0x4F44_435F_494E_5447;

    /// <summary>
    /// Checks one batch of documents, unless another server does.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many failures of the organization nobody acknowledged.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                try
                {
                    await CheckBatchAsync(cancellationToken);
                }
                finally
                {
                    await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
                }
            }

            return await CountOpenAsync(cancellationToken);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Counts the failures nobody acknowledged.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    public Task<int> CountOpenAsync(CancellationToken cancellationToken)
        => db.DocumentIntegrityChecks.CountAsync(static c => c.Failure != null && c.AcknowledgedAt == null, cancellationToken);

    /// <summary>
    /// Checks one document now: whoever finds a damaged file elsewhere has it recorded, audited and alerted about here, once.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the outcome is saved.</returns>
    public async Task CheckAsync(Guid id, CancellationToken cancellationToken)
    {
        db.DiscardChanges();
        var document = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(static d => new { d.RegistrationNumber, d.File }).FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return;
        }

        var signatures = await db.DocumentSignatures.AsNoTracking()
            .Where(s => s.DocumentId == id)
            .Select(static s => new { s.Id, s.Format, s.File, s.Certificate.ValidTo })
            .ToListAsync(cancellationToken);
        var failure = await ReadAsync(document.File, keep: false, cancellationToken) switch
        {
            { IsMissing: true } => IntegrityFailure.FileMissing,
            { IsWhole: false } => IntegrityFailure.FileChanged,
            _ => (IntegrityFailure?)null,
        };
        var copies = await ReadCopiesAsync(id, cancellationToken);
        DateTimeOffset? verifiableUntil = null;
        foreach (var signature in signatures)
        {
            var read = await ReadAsync(signature.File, keep: true, cancellationToken);
            if (!read.IsWhole)
            {
                failure ??= read.IsMissing ? IntegrityFailure.SignatureMissing : IntegrityFailure.SignatureChanged;
            }

            // A copy of the newest file of a cumulative format holds every signature of the document.
            var copy = copies.Find(c => c.SignatureId == signature.Id || (c.Format == signature.Format && SignatureChain.IsCumulative(c.Format)));
            var until = copy is null ? SignatureValidity.Until(signature.Format, read.Content, signature.ValidTo) : SignatureValidity.Until(copy);
            if (until is not null && (verifiableUntil is null || until < verifiableUntil))
            {
                verifiableUntil = until;
            }
        }

        await SaveAsync(id, document.RegistrationNumber, failure, verifiableUntil, cancellationToken);
    }

    /// <summary>
    /// Logs a stored file that is lost or not the registered one.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="failure">What is wrong.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A stored file of document {DocumentId} failed the check: {Failure}")]
    private static partial void LogFailure(ILogger logger, Guid documentId, IntegrityFailure failure);

    /// <summary>
    /// Logs a storage that does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The storage did not give a file, so the check of the stored documents is put off")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    /// <summary>
    /// Checks the documents whose turn has come, those never checked first.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the batch is checked.</returns>
    private async Task CheckBatchAsync(CancellationToken cancellationToken)
    {
        var before = time.GetUtcNow().AddDays(-options.Value.IntervalDays);
        var checks = db.DocumentIntegrityChecks;
        var due = await db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId != null && !checks.Any(c => c.DocumentId == d.Id && c.CheckedAt > before))
            .OrderBy(d => checks.Where(c => c.DocumentId == d.Id).Select(static c => (DateTimeOffset?)c.CheckedAt).FirstOrDefault() ?? DateTimeOffset.UnixEpoch)
            .ThenBy(static d => d.Id)
            .Select(static d => d.Id)
            .Take(options.Value.BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var id in due)
        {
            try
            {
                await CheckAsync(id, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or TimeoutException or UnauthorizedAccessException)
            {
                // Whether the files are whole is not known: nothing is recorded, and the next round asks again.
                LogUnavailable(logger, exception);
                return;
            }
        }
    }

    /// <summary>
    /// Saves the outcome of a check. A document destroyed meanwhile is passed over.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="number">Its registration number.</param>
    /// <param name="failure">What is wrong, if anything.</param>
    /// <param name="verifiableUntil">Until when its signatures can be verified.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is saved.</returns>
    private async Task SaveAsync(Guid id, string? number, IntegrityFailure? failure, DateTimeOffset? verifiableUntil, CancellationToken cancellationToken)
    {
        var check = await db.DocumentIntegrityChecks.FirstOrDefaultAsync(c => c.DocumentId == id, cancellationToken);
        if (check is null)
        {
            check = new DocumentIntegrityCheck(id);
            db.DocumentIntegrityChecks.Add(check);
        }

        if (check.Record(failure, verifiableUntil, time.GetUtcNow()) && failure is { } found)
        {
            LogFailure(logger, id, found);
            audit.Add(AuditActions.DocumentIntegrityFailed, nameof(Document), id.ToString(), $"{number}: {found}");
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception) || DatabaseErrors.IsRace(exception))
        {
            audit.Discard();
            db.DiscardChanges();
        }
    }

    /// <summary>
    /// Reads the long-term copies of a document. A damaged one is no failure of the document: it is marked, audited, and made again
    /// by <c>LongTermCopyStamper</c>, whose alert tells of it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The whole copies; the marks of the others are saved with the outcome of the check.</returns>
    private async Task<List<LongTermCopy>> ReadCopiesAsync(Guid id, CancellationToken cancellationToken)
    {
        List<LongTermCopy> whole = [];
        foreach (var copy in await db.LongTermCopies.Where(c => c.DocumentId == id && c.StorageKey != null).ToListAsync(cancellationToken))
        {
            var version = copy.Current!;
            var read = await ReadAsync(new StoredFile("copy", "application/octet-stream", version.Size, version.Sha256, version.StorageKey), keep: false, cancellationToken);
            if (read.IsWhole)
            {
                whole.Add(copy);
            }
            else if (copy.MarkDamaged(time.GetUtcNow()))
            {
                audit.Add(AuditActions.LongTermCopyDamaged, nameof(Document), id.ToString(), $"{copy.Format}");
            }
        }

        return whole;
    }

    /// <summary>
    /// Reads a stored file and compares its digest with the registered one.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="keep">Whether the caller needs its content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read.</returns>
    private async Task<CheckedFile> ReadAsync(StoredFile file, bool keep, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
            byte[]? content = null;
            string digest;
            if (keep)
            {
                using var memory = new MemoryStream();
                await source.CopyToAsync(memory, cancellationToken);
                content = memory.ToArray();
                digest = Convert.ToHexStringLower(SHA256.HashData(content));
            }
            else
            {
                digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(source, cancellationToken));
            }

            return string.Equals(digest, file.Sha256, StringComparison.OrdinalIgnoreCase)
                ? new CheckedFile(content, IsWhole: true, IsMissing: false)
                : CheckedFile.Changed;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return CheckedFile.Missing;
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException or EndOfStreamException)
        {
            return CheckedFile.Changed;
        }
    }
}
