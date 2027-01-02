using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// Which signatures get a long-term copy, which copies are due, and which are late or damaged (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="holds">The cases held whatever their period is.</param>
internal sealed class LongTermCopySchedule(OrganizationDbContext db, LegalHolds holds)
{
    /// <summary>
    /// The formats whose newest file holds every signature, so only that one gets a copy.
    /// </summary>
    private static readonly List<SignatureFormat> Cumulative = [.. Enum.GetValues<SignatureFormat>().Where(SignatureChain.IsCumulative)];

    /// <summary>
    /// The levels of a container with CAdES inside (<see cref="SignatureChain.InsideOf"/>).
    /// </summary>
    private static readonly List<string> CadesLevels = [SignatureChain.CadesArchive, .. SignatureChain.CadesLevels];

    /// <summary>
    /// The cases whose files are extended: closed or transferred, but for those an approved act may be carried out on any day
    /// (<see cref="DestructionAct.ExecutionDays"/>), unless a hold stops it. An act that waits for its approvals, or whose time to
    /// be carried out is over, may stay so for years and stops nothing; a case being destroyed is closed no more.
    /// </summary>
    /// <param name="now">The current moment.</param>
    /// <returns>The cases.</returns>
    public IQueryable<CaseFile> Cases(DateTimeOffset now)
    {
        var held = holds.HeldCases();
        var acts = db.DestructionActs;
        var since = now.AddDays(-DestructionAct.ExecutionDays);
        return db.CaseFiles.Where(c => (c.State == CaseFileState.Closed || c.State == CaseFileState.Transferred)
            && (held.Contains(c.Id) || !acts.Any(a => a.Id == c.DestructionActId && a.State == DestructionActState.Approved && a.ApprovedAt >= since)));
    }

    /// <summary>
    /// Finds the copies to renew, the most urgent first. A copy found damaged is made anew at once.
    /// </summary>
    /// <param name="formats">The formats in the settings.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="count">The most to find.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their signatures.</returns>
    public Task<List<Guid>> FindDueAsync(List<SignatureFormat> formats, DateTimeOffset now, int count, CancellationToken cancellationToken)
    {
        var cases = Cases(now);
        var documents = db.Documents;
        return db.LongTermCopies.AsNoTracking()
            .Where(c => formats.Contains(c.Format) && c.StorageKey != null && (c.RenewAt <= now || c.DamagedAt != null) && (c.NextAttemptAt == null || c.NextAttemptAt <= now))
            .Where(c => documents.Any(d => d.Id == c.DocumentId && cases.Any(f => f.Id == d.CaseFileId)))
            .OrderBy(static c => c.RenewAt)
            .ThenBy(static c => c.Id)
            .Select(static c => c.SignatureId)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Finds the signatures without a copy: verified by the server, of documents made in the cabinet, whose cases are kept for
    /// ever or up to a known day; the newest file where it holds every signature.
    /// </summary>
    /// <param name="formats">The formats in the settings.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="count">The most to find.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures, of the cases closed first.</returns>
    public Task<List<Guid>> FindNewAsync(List<SignatureFormat> formats, DateTimeOffset now, int count, CancellationToken cancellationToken)
    {
        var copies = db.LongTermCopies;
        var found = from signature in Candidates(formats)
            join document in db.Documents.IgnoreAutoIncludes() on signature.DocumentId equals document.Id
            join caseFile in Cases(now) on document.CaseFileId equals caseFile.Id
            where document.Origin != DocumentOrigin.Imported && (caseFile.RetentionKind == CaseRetentionKind.Permanent || caseFile.RetainUntil != null)
            where !copies.Any(c => c.SignatureId == signature.Id && (c.StorageKey != null || c.NextAttemptAt > now))
            orderby caseFile.ClosedAt, signature.Id
            select signature.Id;
        return found.Take(count).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Reads a signature to work on.
    /// </summary>
    /// <param name="formats">The formats in the settings.</param>
    /// <param name="signatureId">The signature.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or <see langword="null"/> when it is no longer to be extended.</returns>
    public async Task<LongTermCopyTask?> FindAsync(List<SignatureFormat> formats, Guid signatureId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tasks = from signature in Candidates(formats)
            join document in db.Documents.IgnoreAutoIncludes() on signature.DocumentId equals document.Id
            join caseFile in Cases(now) on document.CaseFileId equals caseFile.Id
            where signature.Id == signatureId && document.Origin != DocumentOrigin.Imported
            select new LongTermCopyTask(
                signature.Id,
                document.Id,
                caseFile.Id,
                signature.File,
                signature.Format,
                signature.Level,
                signature.Certificate.ValidTo,
                document.File,
                caseFile.RetentionKind,
                caseFile.RetainUntil);
        var task = await tasks.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (task is null)
        {
            return null;
        }

        var copy = await db.LongTermCopies.AsNoTracking().FirstOrDefaultAsync(c => c.SignatureId == signatureId, cancellationToken);
        return task with { Copy = copy, IsHeld = await holds.HeldCases().ContainsAsync(task.CaseFileId, cancellationToken) };
    }

    /// <summary>
    /// How many time-stamps the organization may still take: the settings limit those of 24 hours.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, zero at least.</returns>
    public async Task<int> CountLeftAsync(LongTermCopyOptions options, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var since = now.AddDays(-1);
        return Math.Max(options.StampsPerDay - await db.LongTermCopyStamps.CountAsync(s => s.StampedAt > since, cancellationToken), 0);
    }

    /// <summary>
    /// Counts the copies that need a person: damaged ones, and renewals later than
    /// <see cref="PreservationOptions.OverdueAfterDays"/>. One that lapsed is told once, by the log and the audit trail.
    /// </summary>
    /// <param name="options">The settings shared with the evidence records.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    public Task<int> CountTroubledAsync(PreservationOptions options, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var before = now.AddDays(-options.OverdueAfterDays);
        var cases = Cases(now);
        var documents = db.Documents;
        return db.LongTermCopies.CountAsync(
            c => (c.DamagedAt != null || (c.RenewAt < before && (c.Failure == null || c.Failure != LongTermCopyFailure.Lapsed)))
                && documents.Any(d => d.Id == c.DocumentId && cases.Any(f => f.Id == d.CaseFileId)),
            cancellationToken);
    }

    /// <summary>
    /// The signatures that may have a copy.
    /// </summary>
    /// <param name="formats">The formats in the settings.</param>
    /// <returns>The signatures.</returns>
    private IQueryable<DocumentSignature> Candidates(List<SignatureFormat> formats)
    {
        // An ASiC-E with CAdES inside has no builder: taken here, such files would fill every batch and hold the others back.
        var signatures = db.DocumentSignatures;
        return signatures.Where(s => formats.Contains(s.Format) && s.Check == SignatureCheck.Server
            && (s.Format != SignatureFormat.AsicE || s.Level == null || !CadesLevels.Contains(s.Level))
            && (!Cumulative.Contains(s.Format) || !signatures.Any(l => l.DocumentId == s.DocumentId && l.CreatedAt > s.CreatedAt)));
    }
}
