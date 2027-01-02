using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Whether the current user reads everything around a document or only what happened since they were put on its route
/// (scoped). Its author and whoever sees the documents of its unit (who read drafts too) read everything; a person who
/// sees it only because it was sent to them or a round of acquaintance named them, and every guest, begins at their admission;
/// one a resolution was given to, as they were assigned; a member of a deal room, once they and the document were both in it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="visibility">Which documents the user sees and why.</param>
internal sealed class DocumentAccess(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility)
{
    /// <summary>
    /// Finds a document the current user may open.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What of it they read, or <see langword="null"/> when they do not see it.</returns>
    public async Task<DocumentReading?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || !await desk.IsVisibleAsync(id, cancellationToken))
        {
            return null;
        }

        // Read around every document, so the row alone: nobody who gets the reading looks at the route.
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null)
        {
            return null;
        }

        if (!visibility.IsGuest)
        {
            var units = await visibility.GetUnitScopeAsync(cancellationToken);
            if (document.AuthorId == me || units is null || units.Contains(document.OrganizationUnitId))
            {
                return new DocumentReading(document, null);
            }
        }

        // The latest admission when the route names the person more than once: the narrower reading. A place on the route a
        // guest held while they worked here is no admission of theirs, whatever else opens the document to them now.
        var left = await visibility.FindDepartureAsync(me, cancellationToken);
        var admitted = await db.DocumentSigners.AsNoTracking()
            .Where(s => s.DocumentId == id && s.UserId == me && (left == null || s.AdmittedAt > left))
            .MaxAsync(static s => (DateTimeOffset?)s.AdmittedAt, cancellationToken);

        // A substitute reads what the participant they stand in for does.
        admitted ??= await visibility.SubstituteSteps(me)
            .Where(s => s.DocumentId == id)
            .MaxAsync(static s => (DateTimeOffset?)s.AdmittedAt, cancellationToken);

        var isOnRoute = admitted is not null;

        // A person a round of acquaintance asked reads what happened since it did.
        var main = document.PackageId ?? document.Id;
        admitted ??= await visibility.AcquaintedEntries(me)
            .Where(e => e.DocumentId == main)
            .MinAsync(static e => (DateTimeOffset?)e.AddedAt, cancellationToken);

        // Whoever a resolution on the document was given to reads what happened since they were assigned.
        admitted ??= await visibility.ResolutionPartsOf(me)
            .Where(a => a.Resolution!.DocumentId == main)
            .MinAsync(static a => (DateTimeOffset?)a.AssignedAt, cancellationToken);

        // The responsible person of a contract reads what happened since they became it, else since it was completed.
        if (admitted is null && await visibility.KeptContracts(me).AnyAsync(t => t.DocumentId == main, cancellationToken))
        {
            var keeper = me.ToString();
            admitted = await db.ContractTermChanges.AsNoTracking()
                .Where(c => c.DocumentId == main && c.Field == ContractField.Responsible && c.After == keeper)
                .MaxAsync(static c => (DateTimeOffset?)c.ChangedAt, cancellationToken) ?? document.CompletedAt;
        }

        // The executor of a citizen's appeal reads what happened since the document was added to it.
        admitted ??= await visibility.AppealFilesOf(me)
            .Where(f => f.DocumentId == main)
            .MinAsync(static f => (DateTimeOffset?)f.LinkedAt, cancellationToken);
        if (admitted is { } since)
        {
            return new DocumentReading(document, since, isOnRoute);
        }

        // A member of a deal room reads what happened since both they and the document were in it.
        var shared = await visibility.DealPlacesOf(me)
            .Join(db.Set<DealRoomDocument>().Where(d => d.DocumentId == main), static m => m.RoomId, static d => d.RoomId, static (m, d) => (DateTimeOffset?)(m.JoinedAt > d.AddedAt ? m.JoinedAt : d.AddedAt))
            .MinAsync(cancellationToken);
        return shared is { } opened ? new DocumentReading(document, opened, IsOnlyInRoom: true) : null;
    }

    /// <summary>
    /// Since when the annulled signatures and the refusals of a document the current user sees are theirs to read.
    /// </summary>
    /// <param name="document">The document with its annulled signatures and refusals.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The moment, or <see langword="null"/> for all of them.</returns>
    public async Task<DateTimeOffset?> FindFormerSinceAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.AnnulledSignatures.Count == 0 && document.Refusals.Count == 0)
        {
            return null;
        }

        // Whoever stopped seeing the document meanwhile reads none of them.
        var reading = await FindAsync(document.Id, cancellationToken);
        return reading is null ? DateTimeOffset.MaxValue : reading.FormerSince;
    }
}
