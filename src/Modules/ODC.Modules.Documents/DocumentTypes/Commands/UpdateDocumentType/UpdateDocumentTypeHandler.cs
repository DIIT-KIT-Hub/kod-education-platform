using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;

/// <summary>
/// Changes the type whole.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="types">The shared rules of the types.</param>
internal sealed class UpdateDocumentTypeHandler(OrganizationDbContext db, DocumentTypeService types) : IRequestHandler<UpdateDocumentTypeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateDocumentTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var type = await db.DocumentTypes.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (type is null)
        {
            return DocumentTypeService.NotFound();
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, type)))
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            type.Rename(request.Name);
            request.Settings.ApplyTo(type);
            return await types.CheckAsync(type, isNew: false, cancellationToken) is { } refused
                ? refused
                : await types.SaveAsync(type, AuditActions.DocumentTypeUpdated, cancellationToken);
        });
    }
}
