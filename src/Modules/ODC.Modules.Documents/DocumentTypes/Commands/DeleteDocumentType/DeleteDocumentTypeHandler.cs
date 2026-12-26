using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.Templates.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;

/// <summary>
/// Deletes the type unless a document has it, now or as it was last sent, or a base route of the organization names it. The type is
/// locked first: a route being saved at the same moment is either seen here or finds the type gone.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="types">The shared rules of the types.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DeleteDocumentTypeHandler(OrganizationDbContext db, DocumentTypeService types, IAuditLogger audit) : IRequestHandler<DeleteDocumentTypeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteDocumentTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync<Result>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                _ = await db.Database.ExecuteSqlAsync($"SELECT 1 FROM document_types WHERE id = {request.Id} FOR UPDATE", ct);
                var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == request.Id, ct);
                if (type is null)
                {
                    return DocumentTypeService.NotFound();
                }

                type.EnsureDeletable();
                if (await db.Documents.AnyAsync(d => d.DocumentTypeId == type.Id, ct)
                    || await db.SentVersions.AnyAsync(v => v.DocumentTypeId == type.Id, ct)
                    || await db.DocumentTemplates.AnyAsync(t => t.DocumentTypeId == type.Id, ct))
                {
                    return DocumentTypeService.InUse();
                }

                if (await types.CountRoutesNamingAsync(type.Id, ct) is > 0 and var named)
                {
                    return DocumentTypeService.InRoute(named);
                }

                db.DocumentTypes.Remove(type);
                return await types.SaveAsync(type, AuditActions.DocumentTypeDeleted, ct);
            },
            cancellationToken));
    }
}
