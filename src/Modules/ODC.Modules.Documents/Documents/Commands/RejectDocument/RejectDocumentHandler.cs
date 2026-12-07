using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.RejectDocument;

/// <summary>
/// Records the decision (the domain checks the turn) and tells the author.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RejectDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<RejectDocumentCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RejectDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents.Include(static d => d.Signers).FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        // A document the person does not see answers like one that does not exist (review L11), never with the
        // validation error of the turn that would tell it exists.
        if (document is null || !await desk.IsVisibleAsync(document.Id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            document.Reject(me, request.Reason, timeProvider.GetUtcNow());
            audit.Add(AuditActions.DocumentRejected, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber}: {request.Reason}");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
