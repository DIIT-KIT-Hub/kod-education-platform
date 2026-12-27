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

        // Nobody is on the route of a destroyed document any more: its title is for whoever sees the documents of its unit.
        var units = await visibility.GetUnitScopeAsync(cancellationToken);
        var lines = db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId == id)
            .Select(static d => new InventoryLine { Id = d.Id, RegistrationNumber = d.RegistrationNumber, RegisteredAt = d.CreatedAt })
            .Concat(db.DestroyedDocuments.AsNoTracking()
                .Where(d => d.CaseFileId == id)
                .Select(static d => new InventoryLine { Id = d.Id, RegistrationNumber = d.RegistrationNumber, RegisteredAt = d.RegisteredAt }));
        var total = await lines.CountAsync(cancellationToken);
        var (page, size) = (request.Paging.CurrentPage, request.Paging.CurrentPageSize);
        var before = (page - 1) * size;
        var sorted = request.Paging.SortBy switch
        {
            "title" => await SortByTitleAsync(lines, id, units, request.Paging.IsDescending, cancellationToken),
            "number" => request.Paging.IsDescending
                ? lines.OrderBy(static l => l.RegistrationNumber == null).ThenByDescending(static l => l.RegistrationNumber).ThenBy(static l => l.Id)
                : lines.OrderBy(static l => l.RegistrationNumber == null).ThenBy(static l => l.RegistrationNumber).ThenBy(static l => l.Id),
            "position" or "registered" when request.Paging.IsDescending => lines
                .OrderByDescending(static l => l.RegisteredAt)
                .ThenByDescending(static l => l.RegistrationNumber)
                .ThenByDescending(static l => l.Id),
            _ => InOrder(lines),
        };
        var shown = await sorted.Skip(before).Take(size).ToListAsync(cancellationToken);

        // The number of a line is its place in the inventory, whatever the list is sorted by.
        var positions = request.Paging.SortBy switch
        {
            "title" or "number" => Number(await InOrder(lines).Select(static l => l.Id).ToListAsync(cancellationToken), static index => index + 1),
            "position" or "registered" when request.Paging.IsDescending => Number(shown.ConvertAll(static l => l.Id), index => total - before - index),
            _ => Number(shown.ConvertAll(static l => l.Id), index => before + index + 1),
        };

        var ids = shown.ConvertAll(static l => l.Id);
        var visible = await visibility.FindAmongAsync(ids, cancellationToken);
        var titles = await visible.Select(static d => new { d.Id, d.Title }).ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
        var acts = db.DestructionActs;
        var destroyed = await db.DestroyedDocuments.AsNoTracking()
            .Where(d => ids.Contains(d.Id))
            .Join(acts, static d => d.ActId, static a => a.Id, static (d, a) => new { d.Id, d.OrganizationUnitId, d.Title, d.FileSha256, a.Year, a.Number })
            .ToDictionaryAsync(static d => d.Id, cancellationToken);

        var items = shown.Select(line =>
        {
            var record = destroyed.GetValueOrDefault(line.Id);
            return new CaseInventoryItemDto(
                positions.GetValueOrDefault(line.Id),
                line.RegistrationNumber,
                line.RegisteredAt,
                titles.ContainsKey(line.Id) ? line.Id : null,
                record is not null && (units is null || units.Contains(record.OrganizationUnitId)) ? record.Title : titles.GetValueOrDefault(line.Id),
                record is null ? null : DestructionAct.NameOf(record.Year, record.Number),
                record?.FileSha256);
        });
        return new PagedResult<CaseInventoryItemDto>([.. items], page, size, total);
    }

    /// <summary>
    /// The lines in the order of the inventory: by registration.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<InventoryLine> InOrder(IQueryable<InventoryLine> lines)
        => lines.OrderBy(static l => l.RegisteredAt).ThenBy(static l => l.RegistrationNumber).ThenBy(static l => l.Id);

    /// <summary>
    /// Numbers lines by their places in a list.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="positionOf">The number of a line in the inventory by its place in the list, from 0.</param>
    /// <returns>The number of each line.</returns>
    private static Dictionary<Guid, int> Number(List<Guid> lines, Func<int, int> positionOf)
        => lines.Select((line, index) => (Line: line, Position: positionOf(index))).ToDictionary(static l => l.Line, static l => l.Position);

    /// <summary>
    /// Sorts the lines by the titles the user is told; the others stand last whatever the direction, ordered by nothing but
    /// their identifiers.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="caseFile">The case.</param>
    /// <param name="units">The units whose documents the user sees, or <see langword="null"/> for every one.</param>
    /// <param name="descending">Whether the last title comes first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sorted query.</returns>
    private async Task<IOrderedQueryable<InventoryLine>> SortByTitleAsync(
        IQueryable<InventoryLine> lines,
        Guid caseFile,
        IReadOnlySet<Guid>? units,
        bool descending,
        CancellationToken cancellationToken)
    {
        var titled = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => d.CaseFileId == caseFile), cancellationToken);
        var records = db.DestroyedDocuments.AsNoTracking().Where(d => d.CaseFileId == caseFile);
        if (units is not null)
        {
            var scope = units.ToList();
            records = records.Where(d => scope.Contains(d.OrganizationUnitId));
        }

        var known = lines.OrderBy(l => !titled.Any(d => d.Id == l.Id) && !records.Any(d => d.Id == l.Id));
        var sorted = descending
            ? known.ThenByDescending(l => titled.Where(d => d.Id == l.Id).Select(static d => d.Title).FirstOrDefault()
                ?? records.Where(d => d.Id == l.Id).Select(static d => d.Title).FirstOrDefault())
            : known.ThenBy(l => titled.Where(d => d.Id == l.Id).Select(static d => d.Title).FirstOrDefault()
                ?? records.Where(d => d.Id == l.Id).Select(static d => d.Title).FirstOrDefault());
        return sorted.ThenBy(static l => l.Id);
    }

    /// <summary>
    /// A line of the inventory as the database reads it: a document of the case or the record of a destroyed one.
    /// </summary>
    private sealed class InventoryLine
    {
        /// <summary>
        /// Gets the document.
        /// </summary>
        public Guid Id { get; init; }

        /// <summary>
        /// Gets the registration number.
        /// </summary>
        public string? RegistrationNumber { get; init; }

        /// <summary>
        /// Gets the moment of registration.
        /// </summary>
        public DateTimeOffset RegisteredAt { get; init; }
    }
}
