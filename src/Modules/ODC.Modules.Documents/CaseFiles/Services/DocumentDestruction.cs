using System.Data;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Destroys the documents of the acts being carried out (scoped). It is the only code of the cabinet that deletes a document
/// somebody signed, and <see cref="DestructionService"/> is its only caller (<c>DestructionBoundaryTests</c>).
/// <para>
/// A package goes in one transaction: its records and the keys of its files are written and its rows deleted together. The
/// files of a case are deleted after its last document, each key forgotten only once its file is gone; so whatever stops the
/// work, the next round goes on from there and nothing is destroyed twice. The case and the act are asked about again in
/// every transaction, the legal holds too: whatever does not agree stops the work and destroys nothing more.
/// </para>
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="holds">The legal holds.</param>
/// <param name="documentFiles">Tells which files are still in use.</param>
/// <param name="storage">The private files.</param>
/// <param name="domainEvents">Tells that a document is gone.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DocumentDestruction(
    OrganizationDbContext db,
    LegalHolds holds,
    DocumentFiles documentFiles,
    IFileStorage storage,
    DomainEvents domainEvents,
    IAuditLogger audit,
    TimeProvider time,
    ILogger<DocumentDestruction> logger)
{
    /// <summary>
    /// The advisory lock of the work ("ODC_DSTR").
    /// </summary>
    private const long LockKey = 0x4F44_435F_4453_5452;

    /// <summary>
    /// How many files are asked about at once.
    /// </summary>
    private const int FileBatchSize = 500;

    /// <summary>
    /// Goes on with every act being carried out. One that cannot go on keeps no other waiting: it is logged, the readiness tells of
    /// it after a day (<see cref="DestructionHealthCheck"/>), and the next round tries it again.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents were destroyed; none while another server works on this organization.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockKey}) AS \"Value\"").SingleAsync(cancellationToken))
            {
                return 0;
            }

            try
            {
                var acts = await db.DestructionActs.AsNoTracking()
                    .Where(static a => a.State == DestructionActState.Executing)
                    .OrderBy(static a => a.ExecutionStartedAt)
                    .Select(static a => new { a.Id, a.Year, a.Number })
                    .ToListAsync(cancellationToken);
                var destroyed = 0;
                foreach (var act in acts)
                {
                    // A broken connection took the lock with it, so nothing more is done in this round.
                    try
                    {
                        destroyed += await CarryOutAsync(act.Id, cancellationToken);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException && db.Database.GetDbConnection().State == ConnectionState.Open)
                    {
                        db.DiscardChanges();
                        audit.Discard();
                        LogStopped(logger, exception, DestructionAct.NameOf(act.Year, act.Number), act.Id);
                    }
                }

                return destroyed;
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
    /// Logs an act that cannot go on.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="number">The number of the act.</param>
    /// <param name="actId">The act.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The act of destruction {Number} ({ActId}) could not be carried out to its end; the next round tries again")]
    private static partial void LogStopped(ILogger logger, Exception exception, string number, Guid actId);

    /// <summary>
    /// Logs a file the storage did not delete.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="actId">The act.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A file of a document destroyed by the act {ActId} could not be deleted; the next round tries again")]
    private static partial void LogFileLeft(ILogger logger, Exception exception, Guid actId);

    /// <summary>
    /// Logs a file another document uses.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="actId">The act.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A file of a document destroyed by the act {ActId} belongs to another document too and stays")]
    private static partial void LogFileShared(ILogger logger, Guid actId);

    /// <summary>
    /// Logs a case whose destruction is finished.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="actId">The act.</param>
    /// <param name="count">How many documents it held.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The case {CaseFileId} was destroyed by the act {ActId}: {Count} documents")]
    private static partial void LogDestroyed(ILogger logger, Guid caseFileId, Guid actId, int count);

    /// <summary>
    /// The living documents a destroyed one was linked with, each with the record of the destroyed one.
    /// </summary>
    /// <param name="ids">The documents being destroyed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The links to keep.</returns>
    private async Task<List<DestroyedDocumentLink>> ReadLinksAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        var links = await db.DocumentLinks.AsNoTracking()
            .Where(l => ids.Contains(l.FromId) != ids.Contains(l.ToId))
            .Select(static l => new { l.FromId, l.ToId, l.Kind })
            .ToListAsync(cancellationToken);
        return links.ConvertAll(l => ids.Contains(l.FromId)
            ? new DestroyedDocumentLink(l.ToId, l.FromId, l.Kind, isIncoming: true)
            : new DestroyedDocumentLink(l.FromId, l.ToId, l.Kind, isIncoming: false));
    }

    /// <summary>
    /// Goes on with one act.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents were destroyed.</returns>
    private async Task<int> CarryOutAsync(Guid actId, CancellationToken cancellationToken)
    {
        var cases = await db.Set<DestructionActCase>().AsNoTracking()
            .Where(c => c.ActId == actId && c.DestroyedAt == null)
            .OrderBy(static c => c.Year)
            .ThenBy(static c => c.Index)
            .Select(static c => c.CaseFileId)
            .ToListAsync(cancellationToken);
        var destroyed = 0;
        foreach (var caseFileId in cases)
        {
            while (await FindNextAsync(caseFileId, cancellationToken) is { } id)
            {
                destroyed += await DestroyPackageAsync(actId, caseFileId, id, cancellationToken);
            }

            if (await DeleteFilesAsync(actId, caseFileId, cancellationToken))
            {
                await CompleteAsync(actId, caseFileId, cancellationToken);
            }
        }

        return destroyed;
    }

    /// <summary>
    /// Finds the next main document of a case.
    /// </summary>
    /// <param name="caseFileId">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or <see langword="null"/> when none is left.</returns>
    private Task<Guid?> FindNextAsync(Guid caseFileId, CancellationToken cancellationToken)
        => db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId == caseFileId && d.PackageId == null)
            .OrderBy(static d => d.FiledAt)
            .ThenBy(static d => d.Id)
            .Select(static d => (Guid?)d.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Destroys a document with its annexes.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="mainId">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents were destroyed.</returns>
    private Task<int> DestroyPackageAsync(Guid actId, Guid caseFileId, Guid mainId, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // An attempt the database took back begins with nothing of the one before.
                db.DiscardChanges();
                _ = await db.Database.ExecuteSqlAsync($"SELECT 1 FROM documents WHERE id = {mainId} OR package_id = {mainId} FOR UPDATE", ct);
                await EnsureAllowedAsync(actId, caseFileId, ct);

                var package = await DocumentPackages.ReadAsync(
                    db,
                    db.Documents.AsNoTracking()
                        .Include(static d => d.DocumentType)
                        .Include(static d => d.Signatures)
                        .Include(static d => d.AnnulledSignatures)
                        .Include(static d => d.SentVersion),
                    mainId,
                    ct) ?? throw new InvalidOperationException("The document to destroy is gone.");
                if (package.Documents.Any(d => d.CaseFileId != caseFileId || !d.CanBeFiled))
                {
                    throw new InvalidOperationException("The package to destroy lies in another case or its work is not over.");
                }

                var now = time.GetUtcNow();
                var ids = package.Documents.Select(static d => d.Id).ToList();
                foreach (var document in package.Documents)
                {
                    db.DestroyedDocuments.Add(new DestroyedDocument(document, caseFileId, actId, now));
                }

                db.DestroyedDocumentLinks.AddRange(await ReadLinksAsync(ids, ct));
                var containers = await db.DocumentImports.Where(i => ids.Contains(i.DocumentId)).Select(static i => i.Container.StorageKey).ToListAsync(ct);
                var imports = db.DocumentImports;
                var reports = await db.EuropeanReports.Where(r => imports.Any(i => i.Id == r.ImportId && ids.Contains(i.DocumentId))).Select(static r => r.File.StorageKey).ToListAsync(ct);

                // The long-term copies go with the signatures they were made of, both versions of each; their rows cascade.
                var copies = await db.LongTermCopies.Where(c => ids.Contains(c.DocumentId)).Select(static c => new { c.StorageKey, c.PreviousStorageKey }).ToListAsync(ct);
                var copied = copies.SelectMany(static c => new[] { c.StorageKey, c.PreviousStorageKey }).OfType<string>();
                var keys = package.Documents.SelectMany(DestroyedFiles.KeysOf).Concat(containers).Concat(reports).Concat(copied).Distinct(StringComparer.Ordinal).ToList();
                var known = await db.DestroyedFiles.Where(f => keys.Contains(f.StorageKey)).Select(static f => f.StorageKey).ToListAsync(ct);
                db.DestroyedFiles.AddRange(keys.Except(known, StringComparer.Ordinal).Select(key => new DestroyedFile(actId, caseFileId, key)));

                // Raised right before the save that writes them: what failed earlier tells nobody of a document that stays.
                ids.ForEach(id => domainEvents.Raise(new ItemDeleted(id)));
                await db.SaveChangesAsync(ct);

                // A hold in force is not deleted, so the database itself refuses to delete the document it names.
                _ = await db.LegalHolds.Where(h => h.DocumentId != null && ids.Contains(h.DocumentId.Value) && h.LiftedAt != null).ExecuteDeleteAsync(ct);

                // The sheets of acquaintance belong to the document and go with it; the database would refuse to delete it before them.
                var rounds = db.AcquaintanceRounds.Where(r => ids.Contains(r.DocumentId));
                var entries = db.AcquaintanceEntries.Where(e => ids.Contains(e.DocumentId) || rounds.Any(r => r.Id == e.RoundId));
                _ = await db.AcquaintanceSignatures.Where(s => entries.Any(e => e.Id == s.EntryId)).ExecuteDeleteAsync(ct);
                _ = await entries.ExecuteDeleteAsync(ct);
                _ = await rounds.ExecuteDeleteAsync(ct);
                var gone = await db.Documents.Where(d => d.PackageId == mainId).ExecuteDeleteAsync(ct);
                gone += await db.Documents.Where(d => d.Id == mainId).ExecuteDeleteAsync(ct);
                return gone == ids.Count ? gone : throw new InvalidOperationException("The package to destroy changed meanwhile.");
            },
            cancellationToken);

    /// <summary>
    /// Refuses to go on unless the act and the case are being destroyed and no legal hold is in force.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when nothing forbids it.</returns>
    private async Task EnsureAllowedAsync(Guid actId, Guid caseFileId, CancellationToken cancellationToken)
    {
        var acts = db.DestructionActs;
        var isUnderWay = await db.CaseFiles.AnyAsync(
            c => c.Id == caseFileId
                && c.State == CaseFileState.Destroying
                && c.DestructionActId == actId
                && acts.Any(a => a.Id == actId && a.State == DestructionActState.Executing && a.ExpertId != null && a.HeadId != null),
            cancellationToken);
        if (!isUnderWay || await holds.HeldCases().ContainsAsync(caseFileId, cancellationToken))
        {
            throw new InvalidOperationException("The case is not being destroyed by this act, or a legal hold covers it.");
        }
    }

    /// <summary>
    /// Deletes the files of the destroyed documents of a case. A file any other document uses stays.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether none is left.</returns>
    private async Task<bool> DeleteFilesAsync(Guid actId, Guid caseFileId, CancellationToken cancellationToken)
    {
        var files = await db.DestroyedFiles.AsNoTracking()
            .Where(f => f.ActId == actId && f.CaseFileId == caseFileId)
            .Select(static f => new { f.Id, f.StorageKey })
            .ToListAsync(cancellationToken);
        var isDone = true;
        foreach (var batch in files.Chunk(FileBatchSize))
        {
            var used = await documentFiles.FindUsedAsync([.. batch.Select(static f => f.StorageKey)], cancellationToken);
            foreach (var file in batch)
            {
                if (used.Contains(file.StorageKey))
                {
                    LogFileShared(logger, actId);
                }
                else
                {
                    try
                    {
                        // Deleting a file that is gone already is no failure.
                        await storage.DeleteAsync(file.StorageKey, cancellationToken);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        LogFileLeft(logger, exception, actId);
                        isDone = false;
                        continue;
                    }
                }

                _ = await db.DestroyedFiles.Where(f => f.Id == file.Id).ExecuteDeleteAsync(cancellationToken);
            }
        }

        return isDone;
    }

    /// <summary>
    /// Marks a case destroyed, and the act carried out with its last case.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="caseFileId">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is saved.</returns>
    private async Task CompleteAsync(Guid actId, Guid caseFileId, CancellationToken cancellationToken)
    {
        db.DiscardChanges();
        if (await db.Documents.AnyAsync(d => d.CaseFileId == caseFileId, cancellationToken))
        {
            throw new InvalidOperationException("Documents are left in the case: an annex lies apart from its main document.");
        }

        // The evidence record proves files that are gone; the act and the records of the destroyed documents stay.
        _ = await db.CaseEvidence.Where(e => e.CaseFileId == caseFileId).ExecuteDeleteAsync(cancellationToken);

        // A package of the case prepared for somebody still holds its documents.
        await PreparedFiles.ExpireAllAsync(db, cancellationToken);

        var act = await db.DestructionActs.Include(static a => a.Cases).SingleAsync(a => a.Id == actId, cancellationToken);
        var caseFile = await db.CaseFiles.SingleAsync(c => c.Id == caseFileId, cancellationToken);
        var count = await db.DestroyedDocuments.CountAsync(d => d.CaseFileId == caseFileId && d.ActId == actId, cancellationToken);
        var now = time.GetUtcNow();
        caseFile.CompleteDestruction(now);
        act.Cases.Single(c => c.CaseFileId == caseFileId).Complete(now);
        audit.Add(AuditActions.CaseFileDestroyed, nameof(CaseFile), caseFileId.ToString(), $"{caseFile.Name}: знищено документів {count}, акт № {act.Name}");
        await db.SaveChangesAsync(cancellationToken);
        LogDestroyed(logger, caseFileId, actId, count);

        // Once more: a package that read the documents before they went may have been saved between the removal above and
        // this save (review R5-F06).
        await PreparedFiles.ExpireAllAsync(db, cancellationToken);

        if (act.Cases.All(static c => c.DestroyedAt is not null))
        {
            var total = await db.DestroyedDocuments.CountAsync(d => d.ActId == actId, cancellationToken);
            act.CompleteExecution(now);
            audit.Add(AuditActions.DestructionActExecuted, nameof(DestructionAct), actId.ToString(), $"№ {act.Name}: знищено справ {act.Cases.Count}, документів {total}");
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
