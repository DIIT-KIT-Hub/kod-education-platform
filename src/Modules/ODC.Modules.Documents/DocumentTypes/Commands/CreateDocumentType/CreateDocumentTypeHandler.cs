using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;

/// <summary>
/// Adds the type once it fits beside the others.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="types">The shared rules of the types.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateDocumentTypeHandler(OrganizationDbContext db, DocumentTypeService types, IAuditLogger audit) : IRequestHandler<CreateDocumentTypeCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDocumentTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                var type = new DocumentType(request.Code, request.Name);
                request.Settings.ApplyTo(type);
                if (await types.CheckAsync(type, isNew: true, ct) is { } refused)
                {
                    return refused;
                }

                db.DocumentTypes.Add(type);
                var saved = await types.SaveAsync(type, AuditActions.DocumentTypeCreated, ct);
                return saved.IsSuccess ? type.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.DocumentTypes.AnyAsync(t => t.Id == created.Value, ct),
            cancellationToken));
    }
}
