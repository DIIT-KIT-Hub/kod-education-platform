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
        var letterheads = await db.Letterheads.AsNoTracking().OrderBy(static l => l.Name).ToListAsync(cancellationToken);
        var types = await db.DocumentTypes.AsNoTracking()
            .Where(static t => t.LetterheadId != null)
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new { t.LetterheadId, t.Name, t.IsBuiltIn })
            .ToListAsync(cancellationToken);
        return letterheads.ConvertAll(l => new LetterheadDto(
            l.Id,
            l.Name,
            l.Kind,
            l.Layout,
            l.IsActive,
            l.HigherBody,
            l.FullName,
            l.ShortName,
            l.UsesDocumentUnit,
            l.Unit,
            l.KindName,
            l.Address,
            l.Phone,
            l.Email,
            l.Website,
            types.FindAll(t => t.LetterheadId == l.Id).ConvertAll(static t => DocumentTypeNames.Display(t.Name, t.IsBuiltIn))));
    }
}
