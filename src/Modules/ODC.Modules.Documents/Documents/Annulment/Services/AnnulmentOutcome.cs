using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Persistence;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// What the end of an act's route means for the document it is about (scoped). The change of that document waits for the
/// caller's save, so the last signature and the annulment are written together or not at all. Every path that may end a route
/// calls it before its save.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="packages">Reads the document with its annexes and records what happens to it.</param>
/// <param name="currentUser">Who ends the route; nobody for a person without an account.</param>
internal sealed class AnnulmentOutcome(OrganizationDbContext db, DocumentPackages packages, ICurrentUser currentUser)
{
    /// <summary>
    /// Annuls the document once every party agreed, or leaves it in force once one refused or the act was withdrawn.
    /// </summary>
    /// <param name="changed">The document whose route may have ended (tracked); any but an act is left alone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SettleAsync(DocumentPackage changed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changed);
        var act = changed.Main;
        if (act.AnnulsDocumentId is not { } originalId
            || act.Status is not (DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Rejected)
            || act.CompletedAt is not { } ended)
        {
            return;
        }

        // The document names the act its parties decide on: an act settled before changes nothing any more.
        if (await packages.LoadAsync(db.Documents, originalId, cancellationToken) is not { } original
            || original.Main.AnnulmentActId != act.Id
            || !original.Main.IsBeingAnnulled)
        {
            return;
        }

        if (act.Status == DocumentStatus.Rejected)
        {
            original.Main.EndAnnulment(ended);
            Record(AuditActions.DocumentAnnulmentDeclined, original, act);
            return;
        }

        original.BecomeAnnulled(currentUser.Id, ended);
        db.DocumentLinks.Add(new DocumentLink(act.Id, originalId, DocumentLinkKind.Annuls, ended));
        Record(AuditActions.DocumentAnnulled, original, act);
    }

    /// <summary>
    /// Takes the acts of a document to the archive with it, or back.
    /// </summary>
    /// <param name="original">The document, archived or restored already (tracked).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task FollowArchiveAsync(DocumentPackage original, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(original);
        var isArchived = original.Main.Status == DocumentStatus.Archived;
        var id = original.Main.Id;
        var acts = await db.Documents
            .IgnoreAutoIncludes()
            .Where(d => d.AnnulsDocumentId == id && d.Status != DocumentStatus.InSigning && (d.Status == DocumentStatus.Archived) != isArchived)
            .ToListAsync(cancellationToken);
        foreach (var act in acts)
        {
            if (isArchived)
            {
                act.ArchiveWithPackage();
            }
            else
            {
                act.Restore();
            }

            packages.Record(isArchived ? AuditActions.DocumentArchived : AuditActions.DocumentRestored, new DocumentPackage(act, []));
        }
    }

    /// <summary>
    /// Records what became of the annulment on every document of the package, naming the act.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="original">The document with its annexes.</param>
    /// <param name="act">The act.</param>
    public void Record(string action, DocumentPackage original, Document act)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(act);
        foreach (var document in original.Documents)
        {
            packages.Record(action, original, document, $"{document.NumberInTrail}: {act.NumberInTrail}");
        }
    }
}
