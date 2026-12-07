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
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// Applies the transition.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeDocumentStatusHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IAuditLogger audit, TimeProvider timeProvider)
    : IRequestHandler<ChangeDocumentStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeDocumentStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Status switch
        {
            DocumentStatus.InSigning => await SubmitAsync(request.Id, cancellationToken),
            DocumentStatus.Draft => await desk.UpdateAsAuthorAsync(request.Id, static document => document.Withdraw(), AuditActions.DocumentWithdrawn, cancellationToken),
            DocumentStatus.Archived => await ArchiveDocumentAsync(request.Id, cancellationToken),
            _ => Result.Failure(Error.Validation(Texts.T("Недопустимий перехід стану."))),
        };
    }

    /// <summary>
    /// Sends a document for signing and tells the signers whose turn came.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private Task<Result> SubmitAsync(Guid id, CancellationToken cancellationToken)
        => desk.UpdateAsAuthorAsync(id, document => document.Submit(timeProvider.GetUtcNow()), AuditActions.DocumentSubmitted, cancellationToken);

    /// <summary>
    /// Archives a signed or rejected document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> ArchiveDocumentAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var document = await db.Documents.Include(static d => d.AnnulledSignatures).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        if (document.AuthorId != me && !currentUser.Has(Permissions.Documents.Manage))
        {
            return Error.Forbidden();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            document.Archive();
            audit.Add(AuditActions.DocumentArchived, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
