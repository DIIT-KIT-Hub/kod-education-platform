using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;

/// <summary>
/// Reads a page of the inventory: the documents the case holds together with the records of those destroyed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class GetCaseInventoryHandler(OrganizationDbContext db, CaseFileDesk desk, DocumentVisibility visibility)
    : IRequestHandler<GetCaseInventoryQuery, Result<PagedResult<CaseInventoryItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<CaseInventoryItemDto>>> HandleAsync(GetCaseInventoryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.CaseFileId;
        var unit = await db.CaseFiles.AsNoTracking().Where(c => c.Id == id).Select(static c => (Guid?)c.OrganizationUnitId).FirstOrDefaultAsync(cancellationToken);
        if (unit is not { } unitId || !(await desk.GetViewScopeAsync(cancellationToken)).Contains(unitId))
        {
            return CaseFileDesk.NotFound();
        }

        if (!(await desk.GetKeepScopeAsync(cancellationToken)).Contains(unitId) && !(await desk.GetDestroyScopeAsync(cancellationToken)).Contains(unitId))
        {
            return Error.Forbidden();
        }

        var lines = db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId == id)
            .Select(static d => new { d.Id, d.RegistrationNumber, RegisteredAt = d.CreatedAt, IsDestroyed = false })
            .Concat(db.DestroyedDocuments.AsNoTracking()
                .Where(d => d.CaseFileId == id)
                .Select(static d => new { d.Id, d.RegistrationNumber, d.RegisteredAt, IsDestroyed = true }));
        var total = await lines.CountAsync(cancellationToken);
        var (page, size) = (request.Paging.CurrentPage, request.Paging.CurrentPageSize);
        var before = (page - 1) * size;
        var shown = await lines
            .OrderBy(static l => l.RegisteredAt)
            .ThenBy(static l => l.RegistrationNumber)
            .Skip(before)
            .Take(size)
            .ToListAsync(cancellationToken);

        var ids = shown.ConvertAll(static l => l.Id);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => ids.Contains(d.Id)), cancellationToken);
        var titles = await visible.Select(static d => new { d.Id, d.Title }).ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
        var acts = db.DestructionActs;
        var destroyed = await db.DestroyedDocuments.AsNoTracking()
            .Where(d => ids.Contains(d.Id))
            .Join(acts, static d => d.ActId, static a => a.Id, static (d, a) => new { d.Id, d.OrganizationUnitId, d.Title, d.FileSha256, a.Year, a.Number })
            .ToDictionaryAsync(static d => d.Id, cancellationToken);

        // Nobody is on the route of a destroyed document any more: its title is for whoever sees the documents of its unit.
        var units = await visibility.GetUnitScopeAsync(cancellationToken);
        var items = shown.Select((line, index) =>
        {
            var record = destroyed.GetValueOrDefault(line.Id);
            return new CaseInventoryItemDto(
                before + index + 1,
                line.RegistrationNumber,
                line.RegisteredAt,
                titles.ContainsKey(line.Id) ? line.Id : null,
                record is not null && (units is null || units.Contains(record.OrganizationUnitId)) ? record.Title : titles.GetValueOrDefault(line.Id),
                record is null ? null : DestructionAct.NameOf(record.Year, record.Number),
                record?.FileSha256);
        });
        return new PagedResult<CaseInventoryItemDto>([.. items], page, size, total);
    }
}
