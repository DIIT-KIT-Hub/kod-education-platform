using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.UpdateDocumentRegistration;

/// <summary>
/// Corrects the line of a document of the registrar's organizations.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="documents">Who sees a document.</param>
/// <param name="desk">Whose documents the user registers and the correspondent.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateDocumentRegistrationHandler(OrganizationDbContext db, DocumentService documents, RegistrationDesk desk, IAuditLogger audit)
    : IRequestHandler<UpdateDocumentRegistrationCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateDocumentRegistrationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var line = await documents.IsVisibleAsync(request.DocumentId, cancellationToken)
            ? await db.DocumentRegistrations.FirstOrDefaultAsync(r => r.DocumentId == request.DocumentId, cancellationToken)
            : null;
        if (line is null)
        {
            return DocumentService.NotFound();
        }

        var unitId = await db.Documents.Where(d => d.Id == line.DocumentId).Select(static d => d.OrganizationUnitId).FirstAsync(cancellationToken);
        if (!(await desk.GetScopeAsync(cancellationToken)).Contains(unitId))
        {
            return Error.Forbidden();
        }

        var completed = await desk.CompleteAsync(request.Facts, line.CorrespondentId, cancellationToken);
        if (!completed.IsSuccess)
        {
            return completed.Error;
        }

        var facts = completed.Value;
        if (line.Flow == DocumentFlow.Incoming && await desk.FindDuplicateAsync(facts, line.DocumentId, cancellationToken) is { } duplicate)
        {
            return RegistrationDesk.Duplicate(duplicate);
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            line.Describe(facts);
            audit.Add(AuditActions.DocumentRegistrationChanged, nameof(Document), line.DocumentId.ToString(), line.Index);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateException exception) when (RegistrationDesk.IsDuplicate(exception))
            {
                db.DiscardChanges();
                audit.Discard();
                return await desk.FindDuplicateAsync(facts, request.DocumentId, cancellationToken) is { } faster
                    ? RegistrationDesk.Duplicate(faster)
                    : throw new DbUpdateConcurrencyException("The earlier registration changed meanwhile.", exception);
            }
        });
    }
}
