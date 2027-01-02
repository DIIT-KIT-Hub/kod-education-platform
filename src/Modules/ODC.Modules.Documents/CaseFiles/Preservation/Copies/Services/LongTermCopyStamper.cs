using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Makes and renews the long-term copies of an organization (scoped): first what is to be renewed, then the signatures without a
/// copy. One server works on an organization at a time (an advisory lock of its database). The authorities are asked and the files
/// are written outside any transaction; a short one then asks again whether the case, the signature and the copy are still the same.
/// A new version is stored, read back and given to the server's verifier before a row names it. The original is only ever read.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="schedule">What is to be done.</param>
/// <param name="builders">Extend the files of each format.</param>
/// <param name="gathering">Gathers the validation data.</param>
/// <param name="authority">The time-stamping authority.</param>
/// <param name="storage">The private files.</param>
/// <param name="integrity">Records a damaged original like the regular check does.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">The settings.</param>
/// <param name="preservation">The settings shared with the evidence records.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LongTermCopyStamper(
    OrganizationDbContext db,
    LongTermCopySchedule schedule,
    IEnumerable<ILongTermCopyBuilder> builders,
    LongTermCopyGathering gathering,
    TimeStampAuthority authority,
    IFileStorage storage,
    DocumentIntegrity integrity,
    IAuditLogger audit,
    IOptions<LongTermCopyOptions> options,
    IOptions<PreservationOptions> preservation,
    TimeProvider time,
    ILogger<LongTermCopyStamper> logger)
{
    /// <summary>
    /// The advisory lock of the work ("ODC_COPY").
    /// </summary>
    private const long LockKey = 0x4F44_435F_434F_5059;

    /// <summary>
    /// How many time-stamps the organization may still take today. Every token the authority gave in this round counts, also one of a
    /// file that was not kept in the end; the rounds after it count the recorded ones.
    /// </summary>
    private int _left;

    /// <summary>
    /// Works on one batch, unless another server does.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many copies are damaged or late.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                try
                {
                    await WorkAsync(cancellationToken);
                }
                finally
                {
                    await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
                }
            }

            return await schedule.CountTroubledAsync(preservation.Value, time.GetUtcNow(), cancellationToken);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Logs a new version of a copy.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="stampedAt">The time of the stamp.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The long-term copy of signature {SignatureId} is stamped at {StampedAt}")]
    private static partial void LogStamped(ILogger logger, Guid signatureId, DateTimeOffset stampedAt);

    /// <summary>
    /// Logs a copy that was not made or renewed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="level">How bad it is.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="failure">The reason.</param>
    [LoggerMessage(Message = "The long-term copy of signature {SignatureId} is not made or renewed: {Failure}")]
    private static partial void LogFailed(ILogger logger, LogLevel level, Guid signatureId, LongTermCopyFailure failure);

    /// <summary>
    /// Logs a damaged copy.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="signatureId">The signature.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The stored long-term copy of signature {SignatureId} is lost or changed; it is made again of the version before or of the original")]
    private static partial void LogDamaged(ILogger logger, Guid signatureId);

    /// <summary>
    /// Logs a storage or a check that does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The storage or a check did not answer, so the work on the long-term copies is put off")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a file that could not be deleted; the sweep of the stored files does it.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A former version of a long-term copy was not deleted; the sweep of stored files will do it")]
    private static partial void LogNotDeleted(ILogger logger, Exception exception);

    /// <summary>
    /// How bad a failure is for the log.
    /// </summary>
    /// <param name="failure">The failure.</param>
    /// <param name="hasCopy">Whether there is a copy that loses its strength.</param>
    /// <returns>The level.</returns>
    private static LogLevel LevelOf(LongTermCopyFailure failure, bool hasCopy) => failure switch
    {
        LongTermCopyFailure.CertificateRevoked or LongTermCopyFailure.Lapsed when hasCopy => LogLevel.Critical,
        LongTermCopyFailure.CheckFailed or LongTermCopyFailure.OriginalDamaged => LogLevel.Error,
        LongTermCopyFailure.NotNeeded => LogLevel.Debug,
        _ => LogLevel.Warning,
    };

    /// <summary>
    /// Whether the case is kept longer than the signature can be verified as it is.
    /// </summary>
    /// <param name="task">The signature.</param>
    /// <param name="content">Its file.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsNeeded(LongTermCopyTask task, byte[] content)
    {
        if (task.IsHeld || task.Copy?.Current is not null || task.RetentionKind == CaseRetentionKind.Permanent || task.RetainUntil is not { } last)
        {
            return true;
        }

        var kept = new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return SignatureValidity.Until(task.Format, content, task.SignerValidTo) is not { } until || until < kept;
    }

    /// <summary>
    /// Works on what is due, within the size of a batch and the time-stamps of the day.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the batch is over or the authority fails.</returns>
    private async Task WorkAsync(CancellationToken cancellationToken)
    {
        var formats = LongTermCopySettings.FormatsOf(options.Value) ?? [];
        var now = time.GetUtcNow();
        _left = await schedule.CountLeftAsync(options.Value, now, cancellationToken);
        var count = Math.Min(options.Value.BatchSize, _left);
        if (count == 0 || formats.Count == 0)
        {
            return;
        }

        var due = await schedule.FindDueAsync(formats, now, count, cancellationToken);
        if (due.Count < count)
        {
            due.AddRange(await schedule.FindNewAsync(formats, now, count - due.Count, cancellationToken));
        }

        foreach (var signatureId in due)
        {
            try
            {
                if (!await ExtendAsync(formats, signatureId, cancellationToken))
                {
                    return;
                }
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
    /// Works on one signature.
    /// </summary>
    /// <param name="formats">The formats in the settings.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether to go on with the next one.</returns>
    private async Task<bool> ExtendAsync(List<SignatureFormat> formats, Guid signatureId, CancellationToken cancellationToken)
    {
        db.DiscardChanges();
        if (await schedule.FindAsync(formats, signatureId, time.GetUtcNow(), cancellationToken) is not { } task)
        {
            return true;
        }

        var inside = task.Format is SignatureFormat.AsicS or SignatureFormat.AsicE ? SignatureChain.InsideOf(task.Level ?? string.Empty) : (SignatureFormat?)null;
        if (builders.FirstOrDefault(b => b.Handles(task.Format, inside)) is not { } builder)
        {
            return true;
        }

        if (await DraftAsync(task, builder, cancellationToken) is not { } draft)
        {
            // The files after it wait too: were they to take what is left, a file of many signers would never get its turn.
            return false;
        }

        await SaveAsync(task, builder.Form, draft, cancellationToken);
        return !draft.IsAuthorityAtFault;
    }

    /// <summary>
    /// Makes the next version.
    /// </summary>
    /// <param name="task">The signature.</param>
    /// <param name="builder">Extends its format.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to save, or <see langword="null"/> when the file needs more time-stamps than are left today.</returns>
    private async Task<LongTermCopyDraft?> DraftAsync(LongTermCopyTask task, ILongTermCopyBuilder builder, CancellationToken cancellationToken)
    {
        var (found, isDamaged, refusal) = await FindBaseAsync(task, builder, cancellationToken);
        if (found is null)
        {
            return LongTermCopyDraft.Failed(refusal ?? LongTermCopyFailure.Unreadable) with { IsCopyDamaged = isDamaged };
        }

        if (found.Reading.StampsNeeded > _left)
        {
            return found.Reading.StampsNeeded > options.Value.StampsPerDay ? LongTermCopyDraft.Failed(LongTermCopyFailure.LimitReached) with { IsCopyDamaged = isDamaged } : null;
        }

        // What was kept beside the copy is about its newest time-stamps, which only the current version has.
        var pending = found.Version is not null && found.Version == task.Copy?.Current ? task.Copy.PendingValidationData : null;
        var (evidence, missing) = await gathering.GatherAsync(found.Reading, pending, cancellationToken);
        if (missing is { } lacking)
        {
            return LongTermCopyDraft.Failed(lacking) with { IsCopyDamaged = isDamaged };
        }

        // A container holds its files itself.
        byte[]? document = null;
        if (task.Format is SignatureFormat.CAdES or SignatureFormat.XAdES)
        {
            document = await ReadAsync(task.Document.StorageKey, task.Document.Sha256, cancellationToken);
        }

        var digest = EvidenceDigests.Parse(preservation.Value.DigestAlgorithm);
        var outcome = await builder.ExtendAsync(
            new LongTermCopySource(found.Content, document, evidence, digest, (imprint, ct) => StampAsync(digest, imprint, ct)),
            cancellationToken);
        if (outcome is not { Content: { } content, Stamp: { Stamp: { } stamp } answer })
        {
            var failure = outcome.Failure ?? LongTermCopyFailure.StampInvalid;
            if (failure == LongTermCopyFailure.OriginalDamaged)
            {
                await integrity.CheckAsync(task.DocumentId, cancellationToken);
            }

            var isAuthority = failure is LongTermCopyFailure.AuthorityUnavailable or LongTermCopyFailure.AuthorityNotAllowed or LongTermCopyFailure.AuthorityRefused
                or LongTermCopyFailure.AuthorityUntrusted or LongTermCopyFailure.StampInvalid or LongTermCopyFailure.StatusUnknown;
            return LongTermCopyDraft.Failed(failure, isAuthority) with { IsCopyDamaged = isDamaged };
        }

        if (await StoreAsync(builder, found.Content, content, document, answer, cancellationToken) is not { } version)
        {
            return LongTermCopyDraft.Failed(LongTermCopyFailure.CheckFailed) with { IsCopyDamaged = isDamaged };
        }

        List<TimeStamp> stamps = [.. outcome.Stamps.Select(static a => a.Stamp).OfType<TimeStamp>()];
        var count = found.Reading.StampCount + stamps.Count;
        var stamping = StampingOf(stamp, digest, count) with { PendingValidationData = await gathering.GatherPendingAsync(stamps, cancellationToken) };
        return new LongTermCopyDraft(version, found.Version, found.Sha256, stamping, null, IsAuthorityAtFault: false)
        {
            IsCopyDamaged = isDamaged,
            Stampings = [.. stamps.Select(s => StampingOf(s, digest, count))],
        };
    }

    /// <summary>
    /// Describes a time-stamp of a new version.
    /// </summary>
    /// <param name="stamp">The time-stamp.</param>
    /// <param name="digest">The digest it stamps.</param>
    /// <param name="count">How many archive time-stamps the version holds.</param>
    /// <returns>The description, without the validation data.</returns>
    private LongTermStamping StampingOf(TimeStamp stamp, EvidenceDigest digest, int count)
    {
        var at = stamp.At.ToUniversalTime();
        var validUntil = new DateTimeOffset(stamp.Authority.NotAfter).ToUniversalTime();
        return new LongTermStamping(
            at,
            stamp.Authority.GetNameInfo(X509NameType.SimpleName, forIssuer: false),
            stamp.Authority.SerialNumber,
            validUntil,
            digest,
            count,
            EvidenceSchedule.RenewAt(preservation.Value, at, validUntil),
            null);
    }

    /// <summary>
    /// Asks the authority for a token and counts the one it gave.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <param name="imprint">What is stamped.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    private async Task<TimeStampAnswer> StampAsync(EvidenceDigest digest, byte[] imprint, CancellationToken cancellationToken)
    {
        var answer = await authority.StampAsync(digest, imprint, cancellationToken);
        if (answer.Token is not null)
        {
            _left--;
        }

        return answer;
    }

    /// <summary>
    /// Finds the file the next version is made of: the copy, else — when it is damaged — the version before it while its own
    /// time-stamp still stands, else the original.
    /// </summary>
    /// <param name="task">The signature.</param>
    /// <param name="builder">Reads its format.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, whether the copy is damaged, and why there is no file.</returns>
    private async Task<(LongTermCopyBase? Found, bool IsDamaged, LongTermCopyFailure? Refusal)> FindBaseAsync(LongTermCopyTask task, ILongTermCopyBuilder builder, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var isDamaged = false;
        foreach (var version in new[] { task.Copy?.Current, task.Copy?.Previous }.OfType<LongTermCopyVersion>())
        {
            var isCurrent = version == task.Copy?.Current;
            if (await ReadAsync(version.StorageKey, version.Sha256, cancellationToken) is not { } content)
            {
                isDamaged = true;
                continue;
            }

            var reading = await builder.ReadAsync(content, cancellationToken);
            var refusal = reading.Failure ?? (LongTermCopyGathering.HasLapsed(reading, now) ? LongTermCopyFailure.Lapsed : (LongTermCopyFailure?)null);
            if (refusal is null)
            {
                return (new LongTermCopyBase(content, version.Sha256, version, reading), isDamaged, null);
            }

            if (isCurrent)
            {
                return (null, isDamaged, refusal);
            }
        }

        if (task.File.Size > options.Value.MaxFileSize)
        {
            return (null, isDamaged, LongTermCopyFailure.TooLarge);
        }

        if (await ReadAsync(task.File.StorageKey, task.File.Sha256, cancellationToken) is not { } original)
        {
            await integrity.CheckAsync(task.DocumentId, cancellationToken);
            return (null, isDamaged, LongTermCopyFailure.OriginalDamaged);
        }

        if (!IsNeeded(task, original))
        {
            return (null, isDamaged, LongTermCopyFailure.NotNeeded);
        }

        var read = await builder.ReadAsync(original, cancellationToken);
        var failure = read.Failure ?? (LongTermCopyGathering.HasLapsed(read, now) ? LongTermCopyFailure.Lapsed : (LongTermCopyFailure?)null);
        return (failure is null ? new LongTermCopyBase(original, task.File.Sha256, null, read) : null, isDamaged, failure);
    }

    /// <summary>
    /// Reads a stored file whole and compares it with what was kept.
    /// </summary>
    /// <param name="storageKey">Its key.</param>
    /// <param name="sha256">Its SHA-256.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The content, or <see langword="null"/> when it is lost or changed.</returns>
    private async Task<byte[]?> ReadAsync(string storageKey, string sha256, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = await storage.OpenReadAsync(storageKey, cancellationToken);
            using var memory = new MemoryStream();
            await source.CopyToAsync(memory, cancellationToken);
            var content = memory.ToArray();
            return string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), sha256, StringComparison.OrdinalIgnoreCase) ? content : null;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or CryptographicException or InvalidDataException or EndOfStreamException)
        {
            return null;
        }
    }

    /// <summary>
    /// Stores a new version, reads it back and has it verified. One that does not pass is deleted.
    /// </summary>
    /// <param name="builder">Verifies its format.</param>
    /// <param name="previous">The file it was made of.</param>
    /// <param name="content">The new version.</param>
    /// <param name="document">The signed document of a detached signature.</param>
    /// <param name="stamp">Its time-stamp.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stored version, or <see langword="null"/>.</returns>
    private async Task<LongTermCopyVersion?> StoreAsync(ILongTermCopyBuilder builder, byte[] previous, byte[] content, byte[]? document, TimeStampAnswer stamp, CancellationToken cancellationToken)
    {
        StoredBlob blob;
        using (var source = new MemoryStream(content, writable: false))
        {
            blob = await storage.SaveAsync(source, DocumentFiles.SignatureCategory, content.Length, cancellationToken);
        }

        if (await ReadAsync(blob.StorageKey, Convert.ToHexStringLower(SHA256.HashData(content)), cancellationToken) is { } stored
            && await builder.CheckAsync(previous, stored, document, stamp, cancellationToken))
        {
            return new LongTermCopyVersion(blob.StorageKey, blob.Sha256, blob.Size);
        }

        await DeleteAsync([blob.StorageKey]);
        return null;
    }

    /// <summary>
    /// Deletes files nothing names. What cannot be deleted now goes with the sweep of the stored files.
    /// </summary>
    /// <param name="storageKeys">Their keys.</param>
    /// <returns>A task.</returns>
    private async Task DeleteAsync(IEnumerable<string> storageKeys)
    {
        foreach (var storageKey in storageKeys)
        {
            try
            {
                await storage.DeleteAsync(storageKey, CancellationToken.None);
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or TimeoutException or UnauthorizedAccessException)
            {
                LogNotDeleted(logger, exception);
            }
        }
    }

    /// <summary>
    /// Saves the outcome, unless the case, the signature or the copy changed meanwhile: the new file is deleted then.
    /// </summary>
    /// <param name="task">The signature.</param>
    /// <param name="form">How its copy is extended.</param>
    /// <param name="draft">The outcome.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is saved.</returns>
    private async Task SaveAsync(LongTermCopyTask task, LongTermCopyForm form, LongTermCopyDraft draft, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> freed = [];
        var isSaved = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // An attempt the database took back begins with nothing of the one before.
                audit.Discard();
                db.DiscardChanges();
                _ = await db.Database.ExecuteSqlAsync($"SELECT 1 FROM case_files WHERE id = {task.CaseFileId} FOR UPDATE", ct);
                if (!await schedule.Cases(time.GetUtcNow()).AnyAsync(c => c.Id == task.CaseFileId, ct)
                    || !await db.Documents.AnyAsync(d => d.Id == task.DocumentId && d.CaseFileId == task.CaseFileId, ct)
                    || !await db.DocumentSignatures.AnyAsync(s => s.Id == task.SignatureId && s.File.Sha256 == task.File.Sha256, ct))
                {
                    return false;
                }

                var copy = await db.LongTermCopies.FirstOrDefaultAsync(c => c.SignatureId == task.SignatureId, ct);
                if (copy?.StorageKey != task.Copy?.StorageKey)
                {
                    return false;
                }

                if (copy is null)
                {
                    copy = new LongTermCopy(task.DocumentId, task.SignatureId, task.File.Sha256, task.Format, form);
                    db.LongTermCopies.Add(copy);
                }

                freed = await ApplyAsync(copy, draft, ct);
                await db.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);
        if (!isSaved)
        {
            await DeleteAsync(draft.Version is { } unused ? [unused.StorageKey] : []);
            return;
        }

        if (draft.IsCopyDamaged)
        {
            LogDamaged(logger, task.SignatureId);
        }

        if (draft.Stamping is { } stamping)
        {
            LogStamped(logger, task.SignatureId, stamping.At);
        }
        else if (draft.Failure is { } failure)
        {
            var level = LevelOf(failure, task.Copy?.Current is not null);
            LogFailed(logger, level, task.SignatureId, failure);
        }

        await DeleteAsync(freed);
    }

    /// <summary>
    /// Changes the row of the copy and adds the audit entries.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <param name="draft">The outcome.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys of the files no longer needed.</returns>
    private async Task<IReadOnlyList<string>> ApplyAsync(LongTermCopy copy, LongTermCopyDraft draft, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var document = copy.DocumentId.ToString();
        if (draft.IsCopyDamaged && copy.MarkDamaged(now))
        {
            audit.Add(AuditActions.LongTermCopyDamaged, nameof(Document), document, $"{copy.Format}");
        }

        if (draft is not { Version: { } version, Stamping: { } stamping })
        {
            var failure = draft.Failure ?? LongTermCopyFailure.StampInvalid;

            // An authority that does not answer is only logged and shown, a damaged original has its entry already, and a copy
            // nobody needs is no failure.
            if (copy.Fail(failure, now)
                && failure is not (LongTermCopyFailure.AuthorityUnavailable or LongTermCopyFailure.OriginalDamaged or LongTermCopyFailure.NotNeeded))
            {
                var action = failure == LongTermCopyFailure.Lapsed ? AuditActions.LongTermCopyLapsed : AuditActions.LongTermCopyFailed;
                audit.Add(action, nameof(Document), document, $"{copy.Format}: {failure}");
            }

            return [];
        }

        var isFirst = copy.Current is null;
        var number = (await db.LongTermCopyStamps.Where(s => s.CopyId == copy.Id).MaxAsync(static s => (int?)s.Number, cancellationToken) ?? 0) + 1;
        var freed = copy.Take(version, draft.MadeOf, stamping);
        db.LongTermCopyStamps.AddRange(draft.Stampings.Select((each, index) => new LongTermCopyStamp(copy.Id, number + index, each, draft.SourceSha256, version.Sha256)));
        audit.Add(
            isFirst ? AuditActions.LongTermCopyCreated : AuditActions.LongTermCopyRenewed,
            nameof(Document),
            document,
            $"{copy.Format}: {stamping.Authority}, позначок часу {stamping.StampCount}");
        return freed;
    }
}
