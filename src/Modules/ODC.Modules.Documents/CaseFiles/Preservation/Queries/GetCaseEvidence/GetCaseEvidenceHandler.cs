using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;

/// <summary>
/// Reads the state of the record.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
internal sealed class GetCaseEvidenceHandler(OrganizationDbContext db, CaseFileDesk desk, IOptions<PreservationOptions> options, TimeProvider time)
    : IRequestHandler<GetCaseEvidenceQuery, Result<CaseEvidenceDto>>
{
    /// <inheritdoc />
    public async Task<Result<CaseEvidenceDto>> HandleAsync(GetCaseEvidenceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindKeptAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        var evidence = await db.CaseEvidence.AsNoTracking().FirstOrDefaultAsync(e => e.CaseFileId == caseFile.Id, cancellationToken);
        return new CaseEvidenceDto(
            options.Value.Enabled,
            StateOf(caseFile, evidence),
            evidence?.FirstStampedAt,
            evidence?.LastStampedAt,
            evidence?.Authority,
            evidence?.AuthorityValidUntil,
            evidence?.RenewalCount ?? 0,
            evidence?.RenewAt,
            evidence?.FileCount ?? 0,
            evidence?.Digest,
            evidence?.Failure,
            evidence?.FailedAt,
            evidence?.NextAttemptAt);
    }

    /// <summary>
    /// Where the record of a case stands.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="evidence">The record.</param>
    /// <returns>The state.</returns>
    private CaseEvidenceState StateOf(CaseFile caseFile, CaseEvidence? evidence)
    {
        if (evidence?.RenewAt is { } renewAt)
        {
            return renewAt <= time.GetUtcNow() ? CaseEvidenceState.RenewalDue : CaseEvidenceState.Kept;
        }

        var isStamped = options.Value.Enabled && caseFile.DocumentCount > 0 && caseFile.State is (CaseFileState.Closed or CaseFileState.Transferred);
        return isStamped ? CaseEvidenceState.Waiting : CaseEvidenceState.None;
    }
}
