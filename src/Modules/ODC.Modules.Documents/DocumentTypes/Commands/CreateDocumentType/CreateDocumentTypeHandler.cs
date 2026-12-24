using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;

/// <summary>
/// Adds the type once it fits beside the others.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="types">The shared rules of the types.</param>
internal sealed class CreateDocumentTypeHandler(OrganizationDbContext db, DocumentTypeService types) : IRequestHandler<CreateDocumentTypeCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDocumentTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var type = new DocumentType(request.Code, request.Name);
            request.Settings.ApplyTo(type);
            if (await types.CheckAsync(type, isNew: true, cancellationToken) is { } refused)
            {
                return refused;
            }

            db.DocumentTypes.Add(type);
            var saved = await types.SaveAsync(type, AuditActions.DocumentTypeCreated, cancellationToken);
            return saved.IsSuccess ? type.Id : saved.Error;
        });
    }
}
