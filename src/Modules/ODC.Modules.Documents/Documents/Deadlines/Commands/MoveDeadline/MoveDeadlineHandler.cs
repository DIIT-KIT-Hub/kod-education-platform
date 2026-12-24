using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;

/// <summary>
/// Moves the deadline of the stage the person was shown, and keeps the change with its reason. A document that went on
/// meanwhile answers 409: the days were chosen for other people.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees and manages a document).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class MoveDeadlineHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<MoveDeadlineCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MoveDeadlineCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                var document = await db.Documents.Include(static d => d.Signers).FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);
                if (document is null || !await desk.IsVisibleAsync(request.Id, cancellationToken))
                {
                    return DocumentService.NotFound();
                }

                if (!await desk.MayManageAsync(document, cancellationToken))
                {
                    return Error.Forbidden();
                }

                if (document.CurrentStage is { } stage && (document.SubmittedAt != request.ShownSending || stage != request.ShownStage))
                {
                    return Error.Conflict(Texts.T("Документ уже перейшов на інший етап. Оновіть сторінку й перегляньте його строк."), RouteDecisions.DocumentChangedCode);
                }

                db.DocumentDeadlineChanges.Add(document.MoveDeadline(request.Day, request.Reason, me, timeProvider.GetUtcNow()));
                audit.Add(AuditActions.DocumentDeadlineMoved, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return Result.Success();
                }
                catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                {
                    // A participant acted at the same moment: everything is decided again on the document as it is now.
                    db.DiscardChanges();
                    audit.Discard();
                }
            }
        });
    }
}
