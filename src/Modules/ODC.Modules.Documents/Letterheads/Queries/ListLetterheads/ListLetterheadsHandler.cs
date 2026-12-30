using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;

/// <summary>
/// Lists the letterheads by name.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListLetterheadsHandler(OrganizationDbContext db) : IRequestHandler<ListLetterheadsQuery, IReadOnlyList<LetterheadDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<LetterheadDto>> HandleAsync(ListLetterheadsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var letterheads = await db.Letterheads.AsNoTracking()
            .OrderBy(static l => l.Name)
            .Select(static l => new { Letterhead = l, Version = EF.Property<uint>(l, Revisions.Version) })
            .ToListAsync(cancellationToken);
        var types = await db.DocumentTypes.AsNoTracking()
            .Where(static t => t.LetterheadId != null)
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new { t.LetterheadId, t.Name, t.IsBuiltIn })
            .ToListAsync(cancellationToken);
        return letterheads.ConvertAll(row => new LetterheadDto(
            row.Letterhead.Id,
            row.Letterhead.Name,
            row.Letterhead.Kind,
            row.Letterhead.Layout,
            row.Letterhead.IsActive,
            row.Letterhead.HigherBody,
            row.Letterhead.FullName,
            row.Letterhead.ShortName,
            row.Letterhead.UsesDocumentUnit,
            row.Letterhead.Unit,
            row.Letterhead.KindName,
            row.Letterhead.Address,
            row.Letterhead.Phone,
            row.Letterhead.Email,
            row.Letterhead.Website,
            types.FindAll(t => t.LetterheadId == row.Letterhead.Id).ConvertAll(static t => DocumentTypeNames.Display(t.Name, t.IsBuiltIn)),
            Revisions.Of(row.Version)));
    }
}
