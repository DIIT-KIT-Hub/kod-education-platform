using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Commands.DeleteDocumentTemplate;

/// <summary>
/// Deletes the template unless a document was made from it, and its file once the database agreed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="templates">The shared rules of the templates.</param>
internal sealed class DeleteDocumentTemplateHandler(OrganizationDbContext db, DocumentTemplateService templates) : IRequestHandler<DeleteDocumentTemplateCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentTemplateCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var template = await db.DocumentTemplates.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (template is null)
        {
            return DocumentTemplateService.NotFound();
        }

        if (await templates.IsUsedAsync(template.Id, cancellationToken))
        {
            return DocumentTemplateService.InUse();
        }

        var file = template.File.StorageKey;
        db.DocumentTemplates.Remove(template);
        var result = await DomainErrors.RunGuardedAsync(() => templates.SaveAsync(template, AuditActions.DocumentTemplateDeleted, cancellationToken));
        if (result.IsSuccess)
        {
            await templates.DeleteUnusedFileAsync(file);
        }

        return result;
    }
}
