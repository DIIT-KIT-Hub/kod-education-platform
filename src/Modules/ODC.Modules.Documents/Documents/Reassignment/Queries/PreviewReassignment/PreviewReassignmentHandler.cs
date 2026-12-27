using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// Reads the documents; one with annexes is one document, and what keeps the person from an annex keeps them from all.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="routes">The routes the user may change.</param>
/// <param name="seals">Whether the new person keeps the seal a step asks for.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class PreviewReassignmentHandler(OrganizationDbContext db, ManagedRoutes routes, SealKeepers seals, TimeProvider timeProvider)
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
        var rows = waiting
            .Select(m => new
            {
                m.Id,
                m.RegistrationNumber,
                m.Title,
                m.OrganizationUnitId,
                m.SubmittedAt,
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
            });

        // An order by what stands in the way needs the answer about every seal, not only about those of the page.
        List<Guid> kept = [];
        if (request.SortBy == "obstacle")
        {
            kept = await FindKeptSealsAsync(to, await rows.Where(static r => r.Role == ParticipantRole.Seal).Select(static r => r.OrganizationUnitId).Distinct().ToListAsync(cancellationToken), cancellationToken);
        }

        var maySign = allowed.Contains(ParticipantRole.Sign);
        var mayApprove = allowed.Contains(ParticipantRole.Approve);
        var mayAcknowledge = allowed.Contains(ParticipantRole.Acknowledge);
        var maySeal = allowed.Contains(ParticipantRole.Seal);
        var sorted = request.SortBy switch
        {
            "document" => rows.OrderByDirection(static r => r.Title, request.IsDescending).ThenBy(static r => r.Id),
            "role" => rows.OrderByDirection(static r => r.Role == ParticipantRole.Sign ? 0 : r.Role == ParticipantRole.Seal ? 1 : r.Role == ParticipantRole.Approve ? 2 : 3, request.IsDescending).ThenBy(static r => r.Id),
            "due" => rows.OrderByColumn(static r => r.DueAt, request.IsDescending).ThenBy(static r => r.Id),

            // The documents that can change hands first, then by what ObstacleOf names.
            "obstacle" => rows.OrderByDirection(
                r => r.IsOnRoute
                    ? 1
                    : (r.Role == ParticipantRole.Sign && !maySign) || (r.Role == ParticipantRole.Approve && !mayApprove) || (r.Role == ParticipantRole.Acknowledge && !mayAcknowledge) || (r.Role == ParticipantRole.Seal && !(maySeal && kept.Contains(r.OrganizationUnitId)))
                        ? 2
                        : r.IsPartlySigned ? 3 : r.IsBeingSigned ? 4 : 0,
                request.IsDescending).ThenBy(static r => r.Id),
            _ => rows.OrderBy(static r => r.SubmittedAt).ThenBy(static r => r.Id),
        };
        var page = await sorted.ToPagedResultAsync(request, cancellationToken);
        var sealable = await FindKeptSealsAsync(to, page.Items.Where(static d => d.Role == ParticipantRole.Seal).Select(static d => d.OrganizationUnitId).Distinct(), cancellationToken);

        List<ReassignableDocumentDto> items =
        [
            .. page.Items.Select(d => new ReassignableDocumentDto(d.Id, d.RegistrationNumber, d.Title, d.Role, d.DueAt, ObstacleOf(d.IsOnRoute, allowed.Contains(d.Role) && (d.Role != ParticipantRole.Seal || sealable.Contains(d.OrganizationUnitId)), d.IsPartlySigned, d.IsBeingSigned))),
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

    /// <summary>
    /// Finds the units whose documents a person may seal: the seal is that of the document's own organization, and whoever
    /// keeps the seal of another one could not put it.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="unitIds">The units of the documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those of them whose seal the person keeps.</returns>
    private async Task<List<Guid>> FindKeptSealsAsync(Guid userId, IEnumerable<Guid> unitIds, CancellationToken cancellationToken)
    {
        List<Guid> kept = [];
        foreach (var unitId in unitIds)
        {
            if ((await seals.FindAsync([userId], unitId, cancellationToken)).Contains(userId))
            {
                kept.Add(unitId);
            }
        }

        return kept;
    }
}
