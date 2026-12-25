using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// Lists the active templates of the type that nothing is left unfilled in.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListDocumentTemplatesHandler(OrganizationDbContext db) : IRequestHandler<ListDocumentTemplatesQuery, IReadOnlyList<DocumentTemplateOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTemplateOptionDto>> HandleAsync(ListDocumentTemplatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var templates = await db.DocumentTemplates.AsNoTracking()
            .Include(static t => t.DocumentType)
            .Where(t => t.DocumentTypeId == request.TypeId && t.IsActive)
            .OrderBy(static t => t.Name)
            .ToListAsync(cancellationToken);

        // The fields of the type may have changed since the file was uploaded.
        return templates
            .FindAll(static t => TemplateFields.Unknown(t.Placeholders, t.DocumentType!.Fields).Count == 0)
            .ConvertAll(static t => new DocumentTemplateOptionDto(t.Id, t.Name, t.DocumentTypeId));
    }
}
