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
        var sorted = request.Expired == true ? cases.OrderBy(static c => c.Year) : cases.OrderByDescending(static c => c.Year);
        var page = await sorted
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
}
