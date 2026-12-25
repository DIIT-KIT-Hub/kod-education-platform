using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;

/// <summary>
/// Reads the report for the cases the user keeps or decides on. Before the first check of a document the end of its
/// signers' certificates stands for the moment.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Where the user keeps cases.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="options">The settings of the checks.</param>
/// <param name="time">The clock.</param>
internal sealed class ListIntegrityChecksHandler(OrganizationDbContext db, CaseFileDesk desk, DocumentVisibility visibility, IOptions<LongTermOptions> options, TimeProvider time)
    : IRequestHandler<ListIntegrityChecksQuery, IntegrityReportDto>
{
    /// <inheritdoc />
    public async Task<IntegrityReportDto> HandleAsync(ListIntegrityChecksQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kept = CaseFileDesk.Within(db.CaseFiles.AsNoTracking(), await desk.GetKeepScopeAsync(cancellationToken)).Select(static c => c.Id);
        var decided = CaseFileDesk.Within(db.CaseFiles.AsNoTracking(), await desk.GetDestroyScopeAsync(cancellationToken)).Select(static c => c.Id);
        var checks = db.DocumentIntegrityChecks;
        var cases = db.CaseFiles;
        var signatures = db.DocumentSignatures;
        var rows = db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId != null && (kept.Contains(d.CaseFileId.Value) || decided.Contains(d.CaseFileId.Value)))
            .Select(d => new
            {
                d.Id,
                d.RegistrationNumber,
                CaseFile = cases.Where(c => c.Id == d.CaseFileId).Select(static c => new CaseFileRefDto(c.Id, c.Year, c.Index, c.Title, c.State)).First(),
                Failure = checks.Where(c => c.DocumentId == d.Id).Select(static c => c.Failure).FirstOrDefault(),
                FailedAt = checks.Where(c => c.DocumentId == d.Id).Select(static c => c.FailedAt).FirstOrDefault(),
                AcknowledgedAt = checks.Where(c => c.DocumentId == d.Id).Select(static c => c.AcknowledgedAt).FirstOrDefault(),
                CheckedAt = checks.Where(c => c.DocumentId == d.Id).Select(static c => (DateTimeOffset?)c.CheckedAt).FirstOrDefault(),
                VerifiableUntil = checks.Where(c => c.DocumentId == d.Id).Select(static c => c.VerifiableUntil).FirstOrDefault()
                    ?? signatures.Where(s => s.DocumentId == d.Id).Select(static s => s.Certificate.ValidTo).Min(),
            });
        if (request.Months is { } months)
        {
            var until = time.GetUtcNow().AddMonths(months);
            rows = rows.Where(r => r.VerifiableUntil < until).OrderBy(static r => r.VerifiableUntil).ThenBy(static r => r.Id);
        }
        else
        {
            rows = rows.Where(static r => r.Failure != null).OrderBy(static r => r.AcknowledgedAt != null).ThenByDescending(static r => r.FailedAt).ThenBy(static r => r.Id);
        }

        var total = await rows.CountAsync(cancellationToken);
        var page = await rows.Skip((request.CurrentPage - 1) * request.CurrentPageSize).Take(request.CurrentPageSize).ToListAsync(cancellationToken);
        var ids = page.ConvertAll(static r => r.Id);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => ids.Contains(d.Id)), cancellationToken);
        var titles = await visible.Select(static d => new { d.Id, d.Title }).ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
        var items = page.ConvertAll(r => new IntegrityItemDto(
            r.Id,
            r.RegistrationNumber,
            titles.GetValueOrDefault(r.Id),
            r.CaseFile,
            r.Failure,
            r.FailedAt,
            r.AcknowledgedAt,
            r.CheckedAt,
            r.VerifiableUntil));
        return new IntegrityReportDto(options.Value.Enabled, options.Value.IntervalDays, new PagedResult<IntegrityItemDto>(items, request.CurrentPage, request.CurrentPageSize, total));
    }
}
