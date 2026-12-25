using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// Reads the documents; one with annexes is one document, and what keeps the person from an annex keeps them from all.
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
        var waiting = await routes.GetDocumentsOfAsync(from, cancellationToken);
        var documents = db.Documents;
        var steps = db.DocumentSigners;
        var page = await waiting
            .OrderBy(static m => m.SubmittedAt)
            .ThenBy(static m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.RegistrationNumber,
                m.Title,
                Role = steps
                    .Where(s => s.UserId == from && s.Status == SignerStatus.Pending && documents.Any(d => d.Id == s.DocumentId && (d.Id == m.Id || d.PackageId == m.Id)))
                    .OrderBy(static s => s.Order)
                    .Select(static s => s.Role)
                    .First(),
                DueAt = steps
                    .Where(s => s.UserId == from && s.Status == SignerStatus.Pending && documents.Any(d => d.Id == s.DocumentId && (d.Id == m.Id || d.PackageId == m.Id)))
                    .Max(static s => s.DueAt),
                IsOnRoute = documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id) && d.Signers.Any(o => o.UserId == to)),
                IsPartlySigned = documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id)
                    && d.Signers.Any(s => s.UserId == from && s.Status != SignerStatus.Pending && s.Status != SignerStatus.Superseded)),
                IsBeingSigned = documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id) && d.SigningTurnUserId != null && d.SigningTurnExpiresAt > now),
            })
            .ToPagedResultAsync(request, cancellationToken);
        List<ReassignableDocumentDto> items =
        [
            .. page.Items.Select(d => new ReassignableDocumentDto(d.Id, d.RegistrationNumber, d.Title, d.Role, d.DueAt, ObstacleOf(d.IsOnRoute, allowed.Contains(d.Role), d.IsPartlySigned, d.IsBeingSigned))),
        ];
        return new PagedResult<ReassignableDocumentDto>(items, page.Page, page.PageSize, page.TotalCount);
    }

    /// <summary>
    /// What keeps the person from a document.
    /// </summary>
    /// <param name="isOnRoute">Whether they are on its route.</param>
    /// <param name="isAllowed">Whether they may take the role.</param>
    /// <param name="isPartlySigned">Whether the person to replace has signed a part of it.</param>
    /// <param name="isBeingSigned">Whether somebody signs it now.</param>
    /// <returns>The obstacle, or <see langword="null"/>.</returns>
    private static ReassignmentObstacle? ObstacleOf(bool isOnRoute, bool isAllowed, bool isPartlySigned, bool isBeingSigned)
    {
        if (isOnRoute)
        {
            return ReassignmentObstacle.OnRoute;
        }

        if (!isAllowed)
        {
            return ReassignmentObstacle.NoPermission;
        }

        if (isPartlySigned)
        {
            return ReassignmentObstacle.PartlySigned;
        }

        return isBeingSigned ? ReassignmentObstacle.BeingSigned : null;
    }
}
