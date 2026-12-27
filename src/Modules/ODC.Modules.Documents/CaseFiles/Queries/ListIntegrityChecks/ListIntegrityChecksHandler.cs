using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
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
                CaseIndex = cases.Where(c => c.Id == d.CaseFileId).Select(static c => c.Index).First(),
                CaseYear = cases.Where(c => c.Id == d.CaseFileId).Select(static c => c.Year).First(),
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
            rows = rows.Where(r => r.VerifiableUntil < until);
        }
        else
        {
            rows = rows.Where(static r => r.Failure != null);
        }

        // Only the titles the user sees are sorted: the documents whose title is not told stand last whatever the direction,
        // ordered by nothing but their identifiers.
        var titled = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var sorted = request.SortBy switch
        {
            "title" => request.IsDescending
                ? rows.OrderBy(r => !titled.Any(d => d.Id == r.Id)).ThenByDescending(r => titled.Where(d => d.Id == r.Id).Select(static d => d.Title).FirstOrDefault())
                : rows.OrderBy(r => !titled.Any(d => d.Id == r.Id)).ThenBy(r => titled.Where(d => d.Id == r.Id).Select(static d => d.Title).FirstOrDefault()),
            "number" => rows.OrderByDirection(static r => r.RegistrationNumber, request.IsDescending),
            "case" => request.IsDescending
                ? rows.OrderByDescending(static r => r.CaseIndex).ThenByDescending(static r => r.CaseYear)
                : rows.OrderBy(static r => r.CaseIndex).ThenBy(static r => r.CaseYear),

            // Enums are stored as names: ordered by meaning, the document's file before its signatures.
            "failure" => rows.OrderByDirection(static r => r.Failure == IntegrityFailure.FileMissing ? 0 : r.Failure == IntegrityFailure.FileChanged ? 1 : r.Failure == IntegrityFailure.SignatureMissing ? 2 : r.Failure == IntegrityFailure.SignatureChanged ? 3 : 4, request.IsDescending),
            "failed" => request.IsDescending
                ? rows.OrderBy(static r => r.FailedAt == null).ThenByDescending(static r => r.FailedAt)
                : rows.OrderBy(static r => r.FailedAt == null).ThenBy(static r => r.FailedAt),
            "until" => request.IsDescending
                ? rows.OrderBy(static r => r.VerifiableUntil == null).ThenByDescending(static r => r.VerifiableUntil)
                : rows.OrderBy(static r => r.VerifiableUntil == null).ThenBy(static r => r.VerifiableUntil),
            "checked" => request.IsDescending
                ? rows.OrderBy(static r => r.CheckedAt == null).ThenByDescending(static r => r.CheckedAt)
                : rows.OrderBy(static r => r.CheckedAt == null).ThenBy(static r => r.CheckedAt),
            _ => request.Months is null
                ? rows.OrderBy(static r => r.AcknowledgedAt != null).ThenByDescending(static r => r.FailedAt)
                : rows.OrderBy(static r => r.VerifiableUntil),
        };

        var total = await rows.CountAsync(cancellationToken);
        var page = await sorted.ThenBy(static r => r.Id).Skip((request.CurrentPage - 1) * request.CurrentPageSize).Take(request.CurrentPageSize).ToListAsync(cancellationToken);
        var ids = page.ConvertAll(static r => r.Id);
        var visible = await visibility.FindAmongAsync(ids, cancellationToken);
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
