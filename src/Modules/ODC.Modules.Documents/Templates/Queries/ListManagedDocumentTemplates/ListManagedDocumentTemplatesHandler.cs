using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;

/// <summary>
/// Lists the templates of the type and compares their places with the fields the type has now.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListManagedDocumentTemplatesHandler(OrganizationDbContext db) : IRequestHandler<ListManagedDocumentTemplatesQuery, IReadOnlyList<DocumentTemplateDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTemplateDto>> HandleAsync(ListManagedDocumentTemplatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var templates = await db.DocumentTemplates.AsNoTracking()
            .Include(static t => t.DocumentType)
            .Include(static t => t.UploadedBy)
            .Where(t => t.DocumentTypeId == request.TypeId)
            .OrderBy(static t => t.Name)
            .ToListAsync(cancellationToken);
        var ids = templates.ConvertAll(static t => (Guid?)t.Id);
        var used = await db.Documents.AsNoTracking()
            .Where(d => ids.Contains(d.TemplateId))
            .Select(static d => d.TemplateId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return templates.ConvertAll(t => new DocumentTemplateDto(
            t.Id,
            t.Name,
            t.DocumentTypeId,
            t.File.FileName,
            t.File.Size,
            t.Placeholders,
            TemplateFields.Unknown(t.Placeholders, t.DocumentType!.Fields),
            t.IsActive,
            t.UploadedAt,
            t.UploadedBy!.FullName,
            !used.Contains(t.Id)));
    }
}
