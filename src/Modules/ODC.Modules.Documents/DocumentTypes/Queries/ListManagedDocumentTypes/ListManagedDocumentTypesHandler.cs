using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Letterheads.Dtos;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;

/// <summary>
/// Lists the types in their order with their use.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListManagedDocumentTypesHandler(OrganizationDbContext db) : IRequestHandler<ListManagedDocumentTypesQuery, IReadOnlyList<DocumentTypeDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTypeDto>> HandleAsync(ListManagedDocumentTypesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var documents = db.Set<Document>();
        var sent = db.Set<SentVersion>();
        var routes = db.Set<SavedRoute>();
        var templates = db.Set<DocumentTemplate>();
        var types = await db.DocumentTypes.AsNoTracking()
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(t => new
            {
                t.Id,
                t.Code,
                t.Name,
                t.Description,
                t.SortOrder,
                t.IsActive,
                t.IsBuiltIn,
                t.NumberTemplate,
                t.HasOwnNumbers,
                RouteId = routes.Where(r => r.Id == t.DefaultRouteId && r.IsShared).Select(static r => (Guid?)r.Id).FirstOrDefault(),
                t.Fields,
                t.NumberedAt,
                t.JournalId,
                t.IsContract,
                t.LetterheadId,
                t.LetterheadRequisites,
                t.RequiresSignedResolutions,
                t.Signs,
                Version = EF.Property<uint>(t, Revisions.Version),
                Count = documents.Count(d => d.DocumentTypeId == t.Id),
                WasSent = sent.Any(v => v.DocumentTypeId == t.Id),
                HasTemplates = templates.Any(x => x.DocumentTypeId == t.Id),
            })
            .ToListAsync(cancellationToken);
        return types.ConvertAll(static t => new DocumentTypeDto(
            t.Id,
            t.Code,
            DocumentTypeNames.Display(t.Name, t.IsBuiltIn),
            t.Description,
            t.SortOrder,
            t.IsActive,
            t.IsBuiltIn,
            t.NumberTemplate,
            t.HasOwnNumbers,
            t.RouteId,
            DocumentFieldDefinitionDto.Of(t.Fields),
            t.Count,
            !t.IsBuiltIn && t.Count == 0 && !t.WasSent && !t.HasTemplates,
            t.NumberedAt,
            t.JournalId,
            t.IsContract,
            DocumentTypeLetterheadDto.Of(t.LetterheadId, t.LetterheadRequisites),
            t.RequiresSignedResolutions,
            t.Signs is null ? null : TypeSignDto.Of(t.Signs),
            TypeSignDto.Of(BuiltInTypeSigns.Of(t.Id)),
            Revisions.Of(t.Version)));
    }
}
