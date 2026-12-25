using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Verifies the evidence record of a case whole against the stored files (scoped): every file read again, every hash tree,
/// every stamp and its authority.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="files">Reads the stored files.</param>
/// <param name="trust">Whether the authorities are trusted.</param>
/// <param name="integrity">Records a damaged file like the regular check does.</param>
/// <param name="alerts">The damaged files the readiness tells of.</param>
/// <param name="organization">The organization.</param>
/// <param name="time">The clock.</param>
internal sealed class EvidenceVerifier(
    OrganizationDbContext db,
    EvidenceFiles files,
    TimeStampTrust trust,
    DocumentIntegrity integrity,
    IntegrityAlerts alerts,
    OrganizationContext organization,
    TimeProvider time)
{
    /// <summary>
    /// Verifies the record of a case.
    /// </summary>
    /// <param name="evidence">The record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was found.</returns>
    public async Task<EvidenceVerification> VerifyAsync(CaseEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Inventory is not { } inventory || !EvidenceRecord.TryDecode(evidence.Record, out var record))
        {
            return new EvidenceVerification(EvidenceProblem.RecordDamaged, null, []);
        }

        var caseFileId = evidence.CaseFileId;
        var algorithms = record.Chains.Select(static c => c[0].Digest).Distinct().ToList();
        var covered = await db.CaseEvidenceFiles.AsNoTracking().Where(f => f.CaseFileId == caseFileId).ToListAsync(cancellationToken);
        var digests = algorithms.ToDictionary(static a => a, a => new List<byte[]> { EvidenceDigests.Hash(a, inventory) });
        foreach (var file in covered)
        {
            var read = await files.ReadAsync(file, algorithms, cancellationToken);
            if (read.Digests is not { } found)
            {
                await TellAsync(file, cancellationToken);
                return new EvidenceVerification(read.IsMissing ? EvidenceProblem.FileMissing : EvidenceProblem.FileChanged, file.DocumentId, []);
            }

            foreach (var (algorithm, values) in digests)
            {
                values.Add(found[algorithm]);
            }
        }

        var (stamps, problem) = EvidenceRecordCheck.Check(record, digest => digests[digest]);
        return new EvidenceVerification(problem ?? await CheckTrustAsync(stamps, cancellationToken), null, stamps);
    }

    /// <summary>
    /// Records a damaged file of a document or a signature, so the finding is one for the check of the files and for this one.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is recorded.</returns>
    private async Task TellAsync(CaseEvidenceFile file, CancellationToken cancellationToken)
    {
        if (file.Kind != EvidenceObjectKind.Received)
        {
            await integrity.CheckAsync(file.DocumentId, cancellationToken);
            alerts.Set(organization.Require().Id, await integrity.CountOpenAsync(cancellationToken));
        }
    }

    /// <summary>
    /// Asks whether the authorities of the stamps are trusted. Of an older stamp whose authority's servers no longer answer,
    /// the status is passed over: the stamp after it, made while the certificate was in force, covers it.
    /// </summary>
    /// <param name="stamps">The verified stamps.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private async Task<EvidenceProblem?> CheckTrustAsync(IReadOnlyList<EvidenceStampFound> stamps, CancellationToken cancellationToken)
    {
        for (var index = 0; index < stamps.Count; index++)
        {
            var result = await trust.CheckAsync(stamps[index].Token, stamps[index].Stamp, cancellationToken);
            if (result == CertificateTrustResult.RevocationUnknown)
            {
                if (index == stamps.Count - 1)
                {
                    return EvidenceProblem.StatusUnknown;
                }
            }
            else if (result != CertificateTrustResult.Trusted)
            {
                return EvidenceProblem.AuthorityUntrusted;
            }
        }

        return new DateTimeOffset(stamps[^1].Stamp.Authority.NotAfter) < time.GetUtcNow() ? EvidenceProblem.RenewedTooLate : null;
    }
}
