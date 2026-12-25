using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Records a decision a participant makes without a signature: an approval, its refusal, an acknowledgement. The person
/// must see the document, the route must wait for them in that very role, and the document must be the one they were
/// shown: nothing of it is signed, so the sending they decided on stands in place of the digest a signer checks. A document
/// with annexes is decided on whole.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="acting">Whose step the person decides.</param>
/// <param name="addressing">Finds the people of the steps the route reaches.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="packages">Records the decision on every document.</param>
/// <param name="registration">Saves the decision and registers the document whose route it ends.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RouteDecisions(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    RouteActing acting,
    RouteAddressing addressing,
    IAuditLogger audit,
    DocumentPackages packages,
    RegistrationCompletion registration,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a decision on a document that was withdrawn, corrected and sent again since it was shown.
    /// </summary>
    public const string DocumentChangedCode = "document_changed";

    /// <summary>
    /// Records a decision.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="role">The role the decision belongs to.</param>
    /// <param name="shownSending">When the document the person was shown had been sent (<see cref="Document.SubmittedAt"/>).</param>
    /// <param name="decide">Makes the decision (the domain checks whether it is awaited): the package, who decides, the
    /// absent participant they stand in for (if they do), the moment.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> DecideAsync(Guid id, ParticipantRole role, DateTimeOffset shownSending, Action<DocumentPackage, Guid, Guid?, DateTimeOffset> decide, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decide);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                // A document the person does not see answers like one that does not exist (review L11).
                var found = await desk.FindPackageAsync(db.Documents.Include(static d => d.Signers), id, cancellationToken);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var package = found.Value;
                if (await acting.FindAsync(package, me, role, cancellationToken) is not { } step)
                {
                    return Error.Conflict(Texts.T("Документ зараз не очікує Вашого рішення."));
                }

                if (!package.WasSentAt(shownSending))
                {
                    return Error.Conflict(Texts.T("Документ змінили й надіслали ще раз. Перегляньте його перед рішенням."), DocumentChangedCode);
                }

                var now = timeProvider.GetUtcNow();
                decide(package, me, step.ActedFor, now);
                await acting.TellSubstitutesAsync(package, me, step, cancellationToken);
                _ = await addressing.OpenAsync(package, now, cancellationToken);
                packages.Record(auditAction, package, step);
                try
                {
                    await registration.SaveAsync(package, cancellationToken);
                    return Result.Success();
                }
                catch (DbUpdateConcurrencyException) when (attempt < DocumentService.MaxSaveAttempts)
                {
                    // Another participant of the stage (or the author) saved the document first: everything is decided again
                    // on the document as it is now.
                    db.DiscardChanges();
                    audit.Discard();
                }
            }
        });
    }
}
