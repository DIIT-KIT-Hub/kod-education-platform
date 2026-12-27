using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFiles;

/// <summary>
/// Pages the nomenclature.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="holds">The legal holds.</param>
internal sealed class ListCaseFilesHandler(OrganizationDbContext db, CaseFileDesk desk, LegalHolds holds) : IRequestHandler<ListCaseFilesQuery, PagedResult<CaseFileListItemDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<CaseFileListItemDto>> HandleAsync(ListCaseFilesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var keeps = await desk.GetKeepScopeAsync(cancellationToken);
        var cases = CaseFileDesk.Within(db.CaseFiles.AsNoTracking(), request.Kept == true ? keeps : await desk.GetViewScopeAsync(cancellationToken));
        if (request.Year is { } year)
        {
            cases = cases.Where(c => c.Year == year);
        }

        if (request.State is { } state)
        {
            cases = cases.Where(c => c.State == state);
        }

        if (request.Expired == true)
        {
            var today = desk.Today;
            cases = cases.Where(c => c.State == CaseFileState.Closed && c.RetentionKind != CaseRetentionKind.Permanent && c.RetainUntil < today && c.DestructionActId == null);
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            cases = cases.Where(c => EF.Functions.ILike(c.Index, pattern, SearchPattern.Escape) || EF.Functions.ILike(c.Title, pattern, SearchPattern.Escape));
        }

        var held = holds.HeldCases();
        var page = await Sort(cases, request)
            .ThenBy(static c => c.Index)
            .ThenById()
            .ToPagedResultAsync(
                rows => rows.Select(c => new
                {
                    c.OrganizationUnitId,
                    Item = new CaseFileListItemDto(
                        c.Id,
                        c.Year,
                        c.Index,
                        c.Title,
                        c.OrganizationUnit!.Name,
                        c.RetentionKind,
                        c.RetentionYears,
                        c.State,
                        c.DocumentCount,
                        c.RetainUntil,
                        held.Contains(c.Id),
                        c.DestructionActId != null,
                        false),
                }),
                request,
                cancellationToken);
        return new PagedResult<CaseFileListItemDto>(
            [.. page.Items.Select(row => row.Item with { CanKeep = keeps.Contains(row.OrganizationUnitId) })],
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    /// <summary>
    /// Sorts the cases by the asked column, the equal ones by the index; a case that is not closed yet has no last day of its
    /// retention and stands last whatever the direction.
    /// </summary>
    /// <param name="cases">The cases.</param>
    /// <param name="request">The sort key and the direction (without a key the latest year, of the expired ones the earliest).</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<CaseFile> Sort(IQueryable<CaseFile> cases, ListCaseFilesQuery request) => request.SortBy switch
    {
        "title" => cases.OrderByDirection(static c => c.Title, request.IsDescending),
        "index" => cases.OrderByDirection(static c => c.Index, request.IsDescending),
        "year" => cases.OrderByDirection(static c => c.Year, request.IsDescending),

        // From the shortest retention to the longest: no term, the years, for ever.
        "retention" => cases.OrderByDirection(static c => c.RetentionKind == CaseRetentionKind.Permanent ? int.MaxValue : c.RetentionYears ?? 0, request.IsDescending),
        "until" => request.IsDescending
            ? cases.OrderBy(static c => c.RetainUntil == null).ThenByDescending(static c => c.RetainUntil)
            : cases.OrderBy(static c => c.RetainUntil == null).ThenBy(static c => c.RetainUntil),
        "documents" => cases.OrderByDirection(static c => c.DocumentCount, request.IsDescending),

        // Enums are stored as names: ordered by the life of a case.
        "state" => cases.OrderByDirection(static c => c.State == CaseFileState.Open ? 0 : c.State == CaseFileState.Closed ? 1 : c.State == CaseFileState.Transferred ? 2 : c.State == CaseFileState.Destroying ? 3 : 4, request.IsDescending),
        _ => cases.OrderByDirection(static c => c.Year, request.Expired != true),
    };
}
