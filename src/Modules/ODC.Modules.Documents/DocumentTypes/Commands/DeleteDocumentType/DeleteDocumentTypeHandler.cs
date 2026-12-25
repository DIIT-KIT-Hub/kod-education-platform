using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;

/// <summary>
/// Deletes the type unless a document has it, now or as it was last sent.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="types">The shared rules of the types.</param>
internal sealed class DeleteDocumentTypeHandler(OrganizationDbContext db, DocumentTypeService types) : IRequestHandler<DeleteDocumentTypeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (type is null)
        {
            return DocumentTypeService.NotFound();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            type.EnsureDeletable();
            if (await db.Documents.AnyAsync(d => d.DocumentTypeId == type.Id, cancellationToken)
                || await db.SentVersions.AnyAsync(v => v.DocumentTypeId == type.Id, cancellationToken)
                || await db.DocumentTemplates.AnyAsync(t => t.DocumentTypeId == type.Id, cancellationToken))
            {
                return DocumentTypeService.InUse();
            }

            db.DocumentTypes.Remove(type);
            return await types.SaveAsync(type, AuditActions.DocumentTypeDeleted, cancellationToken);
        });
    }
}
