using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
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
/// <param name="acting">Whose step the person decides.</param>
/// <param name="packages">Records the decision on every document.</param>
/// <param name="annulment">Leaves the document of a refused act of annulment in force.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RejectDocumentHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, RouteActing acting, DocumentPackages packages, AnnulmentOutcome annulment, TimeProvider timeProvider)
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

        // A document the person does not see answers like one that does not exist (review L11), never with the
        // validation error of the turn that would tell it exists.
        var found = await desk.FindPackageAsync(db.Documents.Include(static d => d.Signers), request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            // Without a step of theirs the domain says that nothing is awaited of them.
            var package = found.Value;
            var step = await acting.FindAsync(package, me, ParticipantRole.Sign, cancellationToken) ?? ActingStep.Own;
            package.Reject(me, request.Reason, timeProvider.GetUtcNow(), step.ActedFor);
            await acting.TellSubstitutesAsync(package, me, step, cancellationToken);
            packages.Record(AuditActions.DocumentRejected, package, step);
            await annulment.SettleAsync(package, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
