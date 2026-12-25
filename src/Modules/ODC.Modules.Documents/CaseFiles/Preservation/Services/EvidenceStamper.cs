using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Stamps the closed cases of an organization and renews their evidence records (scoped): first what is to be renewed, then
/// the cases without a record. One server works on an organization at a time (an advisory lock of its database). The
/// authority is asked outside any transaction, at most once per case and round.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="files">The files of a case.</param>
/// <param name="authority">The time-stamping authority.</param>
/// <param name="integrity">Records a damaged file like the regular check does.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EvidenceStamper(
    OrganizationDbContext db,
    EvidenceFiles files,
    TimeStampAuthority authority,
    DocumentIntegrity integrity,
    IAuditLogger audit,
    IOptions<PreservationOptions> options,
    TimeProvider time,
    ILogger<EvidenceStamper> logger)
{
    /// <summary>
    /// The advisory lock of the work ("ODC_EVID").
    /// </summary>
    private const long LockKey = 0x4F44_435F_4556_4944;

    /// <summary>
    /// Stamps one batch of cases, unless another server does.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many renewals of the organization are late, and how many damaged files nobody acknowledged.</returns>
    public async Task<(int Overdue, int Damaged)> RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                try
                {
                    await StampBatchAsync(cancellationToken);
                }
                finally
                {
                    await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
                }
            }

            return (await CountOverdueAsync(cancellationToken), await integrity.CountOpenAsync(cancellationToken));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Logs a stamped case.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="stampedAt">The time of the stamp.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The evidence record of case {CaseFileId} is stamped at {StampedAt}")]
    private static partial void LogStamped(ILogger logger, Guid caseFileId, DateTimeOffset stampedAt);

    /// <summary>
    /// Logs a case that could not be stamped.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="failure">The reason.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Case {CaseFileId} is not stamped: {Failure}")]
    private static partial void LogFailed(ILogger logger, Guid caseFileId, EvidenceFailure failure);

    /// <summary>
    /// Logs a storage that does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The storage did not give a file, so the stamping of cases is put off")]
    private static partial void LogStorageUnavailable(ILogger logger, Exception exception);

    /// <summary>
    /// Counts the records whose renewal is late.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    private Task<int> CountOverdueAsync(CancellationToken cancellationToken)
    {
        var before = time.GetUtcNow().AddDays(-options.Value.OverdueAfterDays);
        var evidence = db.CaseEvidence;
        return db.CaseFiles.CountAsync(
            c => (c.State == CaseFileState.Closed || c.State == CaseFileState.Transferred) && evidence.Any(e => e.CaseFileId == c.Id && e.RenewAt < before),
            cancellationToken);
    }

    /// <summary>
    /// Stamps the cases whose turn has come.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the batch is over or the authority fails.</returns>
    private async Task StampBatchAsync(CancellationToken cancellationToken)
    {
        foreach (var id in await FindDueAsync(cancellationToken))
        {
            try
            {
                if (!await StampAsync(id, cancellationToken))
                {
                    return;
                }
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or TimeoutException or UnauthorizedAccessException)
            {
                // Whether the files are whole is not known: nothing is recorded, and the next round asks again.
                LogStorageUnavailable(logger, exception);
                return;
            }
        }
    }

    /// <summary>
    /// Finds the cases to stamp: closed ones with documents that have no record, or one that is to be renewed, unless a
    /// failure put them off. A case being destroyed, or destroyed, is left alone.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cases, the renewals first.</returns>
    private async Task<List<Guid>> FindDueAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var wanted = EvidenceDigests.Parse(options.Value.DigestAlgorithm);
        var weaker = EvidenceDigests.All.Where(d => d < wanted).Select(static d => (EvidenceDigest?)d).ToList();
        var evidence = db.CaseEvidence;
        return await db.CaseFiles.AsNoTracking()
            .Where(static c => (c.State == CaseFileState.Closed || c.State == CaseFileState.Transferred) && c.DocumentCount > 0)
            .Where(c => !evidence.Any(e => e.CaseFileId == c.Id && ((e.Record != null && e.RenewAt > now && !weaker.Contains(e.Digest)) || e.NextAttemptAt > now)))
            .OrderBy(c => evidence.Where(e => e.CaseFileId == c.Id).Select(static e => e.RenewAt).FirstOrDefault() == null)
            .ThenBy(c => evidence.Where(e => e.CaseFileId == c.Id).Select(static e => e.RenewAt).FirstOrDefault())
            .ThenBy(static c => c.ClosedAt)
            .ThenBy(static c => c.Id)
            .Select(static c => c.Id)
            .Take(options.Value.BatchSize)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Stamps one case.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether to go on with the next case.</returns>
    private async Task<bool> StampAsync(Guid id, CancellationToken cancellationToken)
    {
        db.DiscardChanges();
        var caseFile = await db.CaseFiles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (caseFile is null)
        {
            return true;
        }

        var evidence = await db.CaseEvidence.AsNoTracking().FirstOrDefaultAsync(e => e.CaseFileId == id, cancellationToken);
        var draft = evidence is { Record: { } record, Inventory: { } inventory, LastStampedAt: { } last }
            ? await RenewAsync(id, record, inventory, last, evidence.RenewAt <= time.GetUtcNow(), cancellationToken)
            : await BeginAsync(caseFile, cancellationToken);
        if (draft is null)
        {
            return true;
        }

        await SaveAsync(caseFile, draft, cancellationToken);
        return !draft.IsAuthorityAtFault;
    }

    /// <summary>
    /// Makes the first record of a case.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to save, or <see langword="null"/> when the case has no files.</returns>
    private async Task<EvidenceDraft?> BeginAsync(CaseFile caseFile, CancellationToken cancellationToken)
    {
        var digest = EvidenceDigests.Parse(options.Value.DigestAlgorithm);
        var (covered, inventory) = await files.ListAsync(caseFile, cancellationToken);
        if (covered.Count == 0)
        {
            return null;
        }

        if (await HashAsync(covered, digest, cancellationToken) is { } damage)
        {
            return EvidenceDraft.Failed(damage);
        }

        List<byte[]> leaves = [.. covered.Select(static f => f.Digest), EvidenceDigests.Hash(digest, inventory)];
        var draft = await AskAsync(
            digest,
            EvidenceTree.ImprintOf(digest, leaves),
            token => new EvidenceRecord([[new ArchiveTimeStamp(digest, EvidenceTree.Build(leaves), token)]]),
            notBefore: null,
            cancellationToken);
        return draft with { Files = covered, Inventory = inventory };
    }

    /// <summary>
    /// Renews a record: with a stamp over the newest one, or, when a stronger digest was chosen, with a new hash tree over the
    /// files and every chain before. A damaged file puts only the new tree off: a record whose time has come still gets its
    /// stamp, or it would lose what it proves of every other file.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="encoded">The record.</param>
    /// <param name="inventory">The list it covers.</param>
    /// <param name="last">The time of its newest stamp.</param>
    /// <param name="isDue">Whether the time of the renewal has come.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to save.</returns>
    private async Task<EvidenceDraft> RenewAsync(Guid id, byte[] encoded, byte[] inventory, DateTimeOffset last, bool isDue, CancellationToken cancellationToken)
    {
        if (!EvidenceRecord.TryDecode(encoded, out var record))
        {
            return EvidenceDraft.Failed(EvidenceFailure.RecordDamaged);
        }

        var digest = record.Newest.Digest;
        var wanted = EvidenceDigests.Parse(options.Value.DigestAlgorithm);
        if (wanted <= digest)
        {
            return await StampAgainAsync(record, last, cancellationToken);
        }

        var covered = await db.CaseEvidenceFiles.AsNoTracking().Where(f => f.CaseFileId == id).ToListAsync(cancellationToken);
        if (await HashAsync(covered, wanted, cancellationToken) is { } damage)
        {
            return isDue ? await StampAgainAsync(record, last, cancellationToken) : EvidenceDraft.Failed(damage);
        }

        var before = EvidenceDigests.Hash(wanted, EvidenceRecord.EncodeSequence(record.Chains));
        List<byte[]> objects = [.. covered.Select(static f => f.Digest), EvidenceDigests.Hash(wanted, inventory)];
        var leaves = objects.ConvertAll(d => EvidenceTree.RenewedLeaf(wanted, d, before));
        var draft = await AskAsync(
            wanted,
            EvidenceTree.ImprintOf(wanted, leaves),
            token => record.WithChain(new ArchiveTimeStamp(wanted, EvidenceTree.Build(leaves), token)),
            last,
            cancellationToken);
        return draft with { Files = covered };
    }

    /// <summary>
    /// Renews a record with a stamp over its newest one, of the same digest.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="last">The time of its newest stamp.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to save.</returns>
    private Task<EvidenceDraft> StampAgainAsync(EvidenceRecord record, DateTimeOffset last, CancellationToken cancellationToken)
    {
        var digest = record.Newest.Digest;
        var covers = EvidenceDigests.Hash(digest, record.Newest.Token);
        return AskAsync(digest, covers, token => record.WithStamp(new ArchiveTimeStamp(digest, [], token)), last, cancellationToken);
    }

    /// <summary>
    /// Reads the files again and sets their digests. A damaged file of a document or a signature is recorded by the check of
    /// the stored files, which alerts about it once; nothing damaged is ever stamped.
    /// </summary>
    /// <param name="covered">The files.</param>
    /// <param name="digest">The digest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What is damaged, or <see langword="null"/>.</returns>
    private async Task<EvidenceFailure?> HashAsync(List<CaseEvidenceFile> covered, EvidenceDigest digest, CancellationToken cancellationToken)
    {
        foreach (var file in covered)
        {
            var read = await files.ReadAsync(file, [digest], cancellationToken);
            if (read.Digests is { } digests)
            {
                file.Hashed(digests[digest]);
                continue;
            }

            if (file.Kind == EvidenceObjectKind.Received)
            {
                return EvidenceFailure.ReceivedFileDamaged;
            }

            await integrity.CheckAsync(file.DocumentId, cancellationToken);
            return EvidenceFailure.FileDamaged;
        }

        return null;
    }

    /// <summary>
    /// Has an imprint stamped and makes the record with the token.
    /// </summary>
    /// <param name="digest">The digest.</param>
    /// <param name="imprint">The imprint.</param>
    /// <param name="recordOf">Makes the record.</param>
    /// <param name="notBefore">The time of the stamp before: the stamps of a record follow one another.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to save.</returns>
    private async Task<EvidenceDraft> AskAsync(
        EvidenceDigest digest,
        byte[] imprint,
        Func<byte[], EvidenceRecord> recordOf,
        DateTimeOffset? notBefore,
        CancellationToken cancellationToken)
    {
        var answer = await authority.StampAsync(digest, imprint, cancellationToken);
        if (answer is not { Token: { } token, Stamp: { } stamp } || stamp.At < notBefore)
        {
            return new EvidenceDraft(null, [], null, answer.Failure ?? EvidenceFailure.StampInvalid, IsAuthorityAtFault: true);
        }

        var at = stamp.At.ToUniversalTime();
        var validUntil = new DateTimeOffset(stamp.Authority.NotAfter).ToUniversalTime();
        var name = stamp.Authority.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        var stamping = new EvidenceStamping(recordOf(token).Encode(), digest, at, name, validUntil, EvidenceSchedule.RenewAt(options.Value, at, validUntil));
        return new EvidenceDraft(stamping, [], null, null, IsAuthorityAtFault: false);
    }

    /// <summary>
    /// Saves the outcome, unless the case began to be destroyed meanwhile.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="draft">The outcome.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is saved.</returns>
    private async Task SaveAsync(CaseFile caseFile, EvidenceDraft draft, CancellationToken cancellationToken)
    {
        var id = caseFile.Id;
        var isSaved = await ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // An attempt the database took back begins with nothing of the one before.
                audit.Discard();
                db.DiscardChanges();
                _ = await db.Database.ExecuteSqlAsync($"SELECT 1 FROM case_files WHERE id = {id} FOR UPDATE", ct);
                if (!await db.CaseFiles.AnyAsync(c => c.Id == id && (c.State == CaseFileState.Closed || c.State == CaseFileState.Transferred), ct))
                {
                    return false;
                }

                await ApplyAsync(caseFile, draft, ct);
                await db.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);
        if (!isSaved)
        {
            return;
        }

        if (draft.Stamping is { } stamping)
        {
            LogStamped(logger, id, stamping.At);
        }
        else if (draft.Failure is { } failure)
        {
            LogFailed(logger, id, failure);
        }
    }

    /// <summary>
    /// Changes the row of the case and its files, and adds the audit entry.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="draft">The outcome.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when everything is ready to be saved.</returns>
    private async Task ApplyAsync(CaseFile caseFile, EvidenceDraft draft, CancellationToken cancellationToken)
    {
        var id = caseFile.Id;
        var evidence = await db.CaseEvidence.FirstOrDefaultAsync(e => e.CaseFileId == id, cancellationToken);
        if (evidence is null)
        {
            evidence = new CaseEvidence(id);
            db.CaseEvidence.Add(evidence);
        }

        if (draft.Stamping is not { } stamping)
        {
            var failure = draft.Failure ?? EvidenceFailure.StampInvalid;

            // An authority that does not answer is only logged and shown, and a damaged file has its entry already.
            if (evidence.Fail(failure, time.GetUtcNow()) && failure is not (EvidenceFailure.AuthorityUnavailable or EvidenceFailure.FileDamaged))
            {
                audit.Add(AuditActions.CaseEvidenceFailed, nameof(CaseFile), id.ToString(), $"{caseFile.Name}: {failure}");
            }

            return;
        }

        if (draft.Inventory is { } inventory)
        {
            evidence.Begin(stamping, inventory, draft.Files.Count);
            db.CaseEvidenceFiles.AddRange(draft.Files);
            audit.Add(AuditActions.CaseEvidenceStamped, nameof(CaseFile), id.ToString(), $"{caseFile.Name}: файлів {draft.Files.Count}, {stamping.Authority}");
            return;
        }

        evidence.Renew(stamping);
        db.CaseEvidenceFiles.UpdateRange(draft.Files);
        audit.Add(AuditActions.CaseEvidenceRenewed, nameof(CaseFile), id.ToString(), $"{caseFile.Name}: поновлень {evidence.RenewalCount}, {stamping.Authority}");
    }
}
