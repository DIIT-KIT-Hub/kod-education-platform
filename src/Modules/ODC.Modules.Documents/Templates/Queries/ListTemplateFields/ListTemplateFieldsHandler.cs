using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Queries.ListTemplateFields;

/// <summary>
/// Lists the places by the fields the type has now.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListTemplateFieldsHandler(OrganizationDbContext db) : IRequestHandler<ListTemplateFieldsQuery, Result<IReadOnlyList<TemplateFieldDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TemplateFieldDto>>> HandleAsync(ListTemplateFieldsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = await db.DocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TypeId, cancellationToken);
        if (type is null)
        {
            return DocumentTypeService.NotFound();
        }

        IReadOnlyList<TemplateFieldDto> fields = [.. TemplateFields.Of(type.Fields).Select(TemplateFieldDto.Of)];
        return Result<IReadOnlyList<TemplateFieldDto>>.Success(fields);
    }
}
