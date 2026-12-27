using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;

/// <summary>
/// Pages the acts.
/// </summary>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="desk">Where the user keeps cases and decides on their destruction.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListDestructionActsHandler(DestructionActDesk acts, CaseFileDesk desk, ICurrentUser currentUser)
    : IRequestHandler<ListDestructionActsQuery, PagedResult<DestructionActListItemDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<DestructionActListItemDto>> HandleAsync(ListDestructionActsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var visible = (await acts.GetVisibleAsync(cancellationToken)).AsNoTracking();
        if (request.AwaitingMe == true)
        {
            var me = currentUser.Id;
            var asExpert = Within(visible.Where(static a => a.ExpertId == null), await desk.GetKeepScopeAsync(cancellationToken)).Select(static a => a.Id);
            var asHead = Within(visible.Where(static a => a.HeadId == null), await desk.GetDestroyScopeAsync(cancellationToken)).Select(static a => a.Id);
            visible = visible.Where(a => a.State == DestructionActState.Pending
                && a.PreparedById != me
                && (a.ExpertId == null || a.ExpertId != me)
                && (a.HeadId == null || a.HeadId != me)
                && (asExpert.Contains(a.Id) || asHead.Contains(a.Id)));
        }

        var page = await Sort(visible, request)
            .ThenById()
            .ToPagedResultAsync(
                static rows => rows.Select(static a => new
                {
                    a.Id,
                    a.Year,
                    a.Number,
                    a.State,
                    a.PreparedAt,
                    PreparedByName = a.PreparedBy!.LastName + " " + a.PreparedBy.FirstName,
                    CaseCount = a.Cases.Count,
                    DocumentCount = a.Cases.Sum(static c => c.DocumentCount),
                    a.ExpertId,
                    a.HeadId,
                    a.ApprovedAt,
                }),
                request,
                cancellationToken);
        return new PagedResult<DestructionActListItemDto>(
            [
                .. page.Items.Select(static a => new DestructionActListItemDto(
                    a.Id,
                    DestructionAct.NameOf(a.Year, a.Number),
                    a.State,
                    a.PreparedAt,
                    a.PreparedByName,
                    a.CaseCount,
                    a.DocumentCount,
                    a.ExpertId is not null,
                    a.HeadId is not null,
                    a.ApprovedAt?.AddDays(DestructionAct.ExecutionDays))),
            ],
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    /// <summary>
    /// Sorts the acts by the asked column.
    /// </summary>
    /// <param name="found">The acts.</param>
    /// <param name="request">The sort key and the direction (without a key the latest act comes first).</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<DestructionAct> Sort(IQueryable<DestructionAct> found, ListDestructionActsQuery request) => request.SortBy switch
    {
        // The name of an act is its year and its number in it.
        "name" => request.IsDescending
            ? found.OrderByDescending(static a => a.Year).ThenByDescending(static a => a.Number)
            : found.OrderBy(static a => a.Year).ThenBy(static a => a.Number),
        "prepared" => found.OrderByDirection(static a => a.PreparedAt, request.IsDescending),
        "cases" => found.OrderByDirection(static a => a.Cases.Count, request.IsDescending),
        "documents" => found.OrderByDirection(static a => a.Cases.Sum(static c => c.DocumentCount), request.IsDescending),
        "approvals" => found.OrderByDirection(static a => (a.ExpertId != null ? 1 : 0) + (a.HeadId != null ? 1 : 0), request.IsDescending),

        // Enums are stored as names: ordered by the life of an act.
        "state" => found.OrderByDirection(static a => a.State == DestructionActState.Pending ? 0 : a.State == DestructionActState.Approved ? 1 : a.State == DestructionActState.Refused ? 2 : a.State == DestructionActState.Cancelled ? 3 : a.State == DestructionActState.Executing ? 4 : 5, request.IsDescending),
        _ => found.OrderByDescending(static a => a.PreparedAt),
    };

    /// <summary>
    /// Restricts acts to those whose every case lies in a scope.
    /// </summary>
    /// <param name="found">The acts.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The restricted query.</returns>
    private static IQueryable<DestructionAct> Within(IQueryable<DestructionAct> found, AdministrationScope scope)
    {
        if (scope.Units is null)
        {
            return found;
        }

        var units = scope.Units.ToList();
        return found.Where(a => a.Cases.All(c => units.Contains(c.OrganizationUnitId)));
    }
}
