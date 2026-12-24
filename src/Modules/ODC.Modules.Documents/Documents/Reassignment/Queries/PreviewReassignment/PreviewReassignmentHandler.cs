using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// Reads the documents.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="routes">The routes the user may change.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class PreviewReassignmentHandler(OrganizationDbContext db, ManagedRoutes routes, TimeProvider timeProvider)
    : IRequestHandler<PreviewReassignmentQuery, Result<PagedResult<ReassignableDocumentDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<ReassignableDocumentDto>>> HandleAsync(PreviewReassignmentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var from = request.FromId.GetValueOrDefault();
        var to = request.ToId.GetValueOrDefault();
        if (await routes.CheckPeopleAsync(from, to, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var now = timeProvider.GetUtcNow();
        var allowed = await routes.GetRolesOfAsync(to, cancellationToken);
        var steps = await routes.GetStepsAsync(from, cancellationToken);
        var documents = db.Documents;
        var page = await steps
            .Join(documents, static s => s.DocumentId, static d => d.Id, static (s, d) => new { Step = s, Document = d })
            .OrderBy(static x => x.Document.SubmittedAt)
            .ThenBy(static x => x.Document.Id)
            .Select(x => new
            {
                x.Document.Id,
                x.Document.RegistrationNumber,
                x.Document.Title,
                x.Step.Role,
                x.Step.DueAt,
                IsOnRoute = x.Document.Signers.Any(o => o.UserId == to),
                IsBeingSigned = x.Document.SigningTurnUserId != null && x.Document.SigningTurnExpiresAt > now,
            })
            .ToPagedResultAsync(request, cancellationToken);
        List<ReassignableDocumentDto> items =
        [
            .. page.Items.Select(d => new ReassignableDocumentDto(d.Id, d.RegistrationNumber, d.Title, d.Role, d.DueAt, ObstacleOf(d.IsOnRoute, allowed.Contains(d.Role), d.IsBeingSigned))),
        ];
        return new PagedResult<ReassignableDocumentDto>(items, page.Page, page.PageSize, page.TotalCount);
    }

    /// <summary>
    /// What keeps the person from a document.
    /// </summary>
    /// <param name="isOnRoute">Whether they are on its route.</param>
    /// <param name="isAllowed">Whether they may take the role.</param>
    /// <param name="isBeingSigned">Whether somebody signs it now.</param>
    /// <returns>The obstacle, or <see langword="null"/>.</returns>
    private static ReassignmentObstacle? ObstacleOf(bool isOnRoute, bool isAllowed, bool isBeingSigned)
    {
        if (isOnRoute)
        {
            return ReassignmentObstacle.OnRoute;
        }

        if (!isAllowed)
        {
            return ReassignmentObstacle.NoPermission;
        }

        return isBeingSigned ? ReassignmentObstacle.BeingSigned : null;
    }
}
