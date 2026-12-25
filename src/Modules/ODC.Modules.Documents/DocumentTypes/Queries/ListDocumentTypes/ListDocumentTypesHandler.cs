using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;

/// <summary>
/// Lists the types in their order.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Whether the user is a guest and which documents they see.</param>
internal sealed class ListDocumentTypesHandler(OrganizationDbContext db, DocumentVisibility visibility) : IRequestHandler<ListDocumentTypesQuery, IReadOnlyList<DocumentTypeOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTypeOptionDto>> HandleAsync(ListDocumentTypesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var types = db.DocumentTypes.AsNoTracking();
        if (visibility.IsGuest)
        {
            var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
            var withheld = await visibility.GetWithheldAsync(cancellationToken);
            var seen = await types
                .Where(t => documents.Any(d => (d.DocumentTypeId == t.Id && !withheld.Contains(d.Id)) || (d.SentVersion!.DocumentTypeId == t.Id && withheld.Contains(d.Id))))
                .OrderBy(static t => t.SortOrder)
                .ThenBy(static t => t.Name)
                .Select(static t => new { t.Id, t.Name, t.IsBuiltIn, t.IsActive })
                .ToListAsync(cancellationToken);
            return seen.ConvertAll(static t => new DocumentTypeOptionDto(t.Id, DocumentTypeNames.Display(t.Name, t.IsBuiltIn), null, t.IsActive, null, [], null, false));
        }

        // A route taken back to a personal one is nobody's to be offered.
        var routes = db.Set<SavedRoute>();
        var all = await types
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.IsBuiltIn,
                t.Description,
                t.IsActive,
                RouteId = routes.Where(r => r.Id == t.DefaultRouteId && r.IsShared).Select(static r => (Guid?)r.Id).FirstOrDefault(),
                t.Fields,
                t.NumberedAt,
                t.IsContract,
            })
            .ToListAsync(cancellationToken);
        return all.ConvertAll(static t => new DocumentTypeOptionDto(
            t.Id,
            DocumentTypeNames.Display(t.Name, t.IsBuiltIn),
            t.Description,
            t.IsActive,
            t.RouteId,
            DocumentFieldDefinitionDto.Of(t.Fields),
            t.NumberedAt,
            t.IsContract));
    }
}
