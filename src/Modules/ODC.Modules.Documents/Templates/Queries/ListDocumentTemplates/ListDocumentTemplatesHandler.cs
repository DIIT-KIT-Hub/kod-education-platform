using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// Lists the active templates that nothing is left unfilled in: of one type, or of every type authors may choose.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListDocumentTemplatesHandler(OrganizationDbContext db) : IRequestHandler<ListDocumentTemplatesQuery, IReadOnlyList<DocumentTemplateOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentTemplateOptionDto>> HandleAsync(ListDocumentTemplatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var active = db.DocumentTemplates.AsNoTracking()
            .Include(static t => t.DocumentType)
            .Where(static t => t.IsActive);

        // A document keeps a type that is not offered any more, so the templates of a named one are listed whatever its state.
        var asked = request.TypeId is { } typeId
            ? active.Where(t => t.DocumentTypeId == typeId)
            : active.Where(static t => t.DocumentType!.IsActive);
        var templates = await asked
            .OrderBy(static t => t.DocumentType!.SortOrder)
            .ThenBy(static t => t.DocumentType!.Name)
            .ThenBy(static t => t.Name)
            .ToListAsync(cancellationToken);

        // The fields of the type may have changed since the file was uploaded.
        return templates
            .FindAll(static t => TemplateFields.Unknown(t.Placeholders, t.DocumentType!.Fields).Count == 0)
            .ConvertAll(static t => new DocumentTemplateOptionDto(
                t.Id,
                t.Name,
                t.DocumentTypeId,
                DocumentTypeNames.Display(t.DocumentType!.Name, t.DocumentType.IsBuiltIn),
                PlacesOf(t.Placeholders, t.DocumentType.Fields)));
    }

    /// <summary>
    /// Describes the places of a file. An own field of the type wins over a common place of the same key.
    /// </summary>
    /// <param name="placeholders">The places, each of them known.</param>
    /// <param name="fields">The own fields of the type.</param>
    /// <returns>The places in their order.</returns>
    private static List<TemplateOptionFieldDto> PlacesOf(IReadOnlyList<string> placeholders, IReadOnlyList<DocumentFieldDefinition> fields)
    {
        var own = fields.Select(static f => f.Key).ToHashSet(StringComparer.Ordinal);
        var labels = TemplateFields.Of(fields).ToDictionary(static f => f.Key, static f => f.Label, StringComparer.Ordinal);
        return [.. placeholders.Select(p => new TemplateOptionFieldDto(p, labels[p], SourceOf(p, own)))];
    }

    /// <summary>
    /// Tells where the value of a place comes from.
    /// </summary>
    /// <param name="key">The key of the place.</param>
    /// <param name="own">The keys of the own fields of the type.</param>
    /// <returns>The source.</returns>
    private static TemplateFieldSource SourceOf(string key, HashSet<string> own)
    {
        if (own.Contains(key))
        {
            return TemplateFieldSource.TypeField;
        }

        return key == TemplateFields.Title ? TemplateFieldSource.Title : TemplateFieldSource.Automatic;
    }
}
