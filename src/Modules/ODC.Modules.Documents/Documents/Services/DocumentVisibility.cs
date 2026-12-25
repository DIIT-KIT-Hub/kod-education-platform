using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Which documents the current user sees (scoped). Someone who works in the organization sees their own, those sent to
/// them for signing (<see cref="SentRoutes"/>: never a draft that only names them, audit finding OBJ-09), and every
/// document with <c>documents.view.all</c>, else those of the organizations where a position of theirs grants
/// <c>documents.view.organization</c> and of the units where one grants <c>documents.view.unit</c> (the platform's
/// <see cref="IAccessScope"/>; audit finding TEN-07). Whoever a resolution on a document is given to sees it, once it was
/// sent, for as long as the resolution names them and is not called off (<see cref="ResolutionPartsOf"/>), as its participants
/// do. A guest — a person of
/// another organization, or one who left this one — sees only the documents a member sent them for signing, and of a
/// former member only since they left (<see cref="DocumentSigner.AdmittedAt"/> after <c>Member.LeftAt</c>): never what
/// they authored or signed while they worked there (review R2-T01). Whoever sees a document only as a participant of its route sees what
/// they were sent: while the author corrects one that came back, its <see cref="SentVersion"/>
/// (<see cref="FindShownVersionAsync"/>, <see cref="GetWithheldAsync"/>; review R2-C02).
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">The units and organizations of the user's positions.</param>
/// <param name="organization">Why the user acts in the organization (a member or a guest).</param>
/// <param name="db">The organization's database (when a guest left it).</param>
/// <param name="timeProvider">The clock (whom the user stands in for today: <see cref="ActiveAbsences"/>).</param>
internal sealed class DocumentVisibility(ICurrentUser currentUser, IAccessScope accessScope, OrganizationContext organization, OrganizationDbContext db, TimeProvider timeProvider)
{
    /// <summary>
    /// Gets a value indicating whether the current user acts in the organization as a guest (a participant from
    /// elsewhere or a former member): only an admission shows them a document.
    /// </summary>
    public bool IsGuest => organization.Access == OrganizationAccess.Guest;

    /// <summary>
    /// The places on routes whose document reached the participant, whatever their role and stage: it is with its participants (<see cref="Document.IsSent"/>),
    /// or it was sent to them before (a refused document keeps the moment it was sent, so a person put on its route while
    /// it is being corrected waits until it is sent again), or it keeps a signature of theirs annulled since they were put
    /// on this route, whose evidence stays theirs to see (they were on the route every time it was sent since, so its last
    /// sent version is one they were sent; one taken off and put on again waits). A draft, a withdrawn document too, opens to
    /// nobody else on its route (audit finding OBJ-09).
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <returns>The places on routes.</returns>
    public static IQueryable<DocumentSigner> SentRoutes(OrganizationDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var documents = db.Set<Document>();
        return db.Set<DocumentSigner>().AsNoTracking().Where(s => documents.Any(d => d.Id == s.DocumentId
            && (d.Status == DocumentStatus.InSigning
                || d.Status == DocumentStatus.Signed
                || d.Status == DocumentStatus.Approved
                || d.Status == DocumentStatus.Annulled
                || d.SubmittedAt >= s.AdmittedAt
                || d.AnnulledSignatures.Any(a => (a.ActedForUserId ?? a.UserId) == s.UserId && a.AnnulledAt >= s.AdmittedAt))));
    }

    /// <summary>
    /// Returns the units whose documents the current user may see beyond own documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units, or <see langword="null"/> for every document.</returns>
    public async Task<IReadOnlySet<Guid>?> GetUnitScopeAsync(CancellationToken cancellationToken)
    {
        if (IsGuest)
        {
            return new HashSet<Guid>();
        }

        if (currentUser.Has(Permissions.Documents.ViewAll))
        {
            return null;
        }

        // Each permission opens the documents where a position grants it: the head of one nested organization is an
        // ordinary employee of another (audit finding TEN-07).
        var organizations = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.ViewOrganization, cancellationToken);
        return organizations.Units is { } units
            ? units.Union(await accessScope.GetUnitScopeAsync(Permissions.Documents.ViewUnit, cancellationToken)).ToHashSet()
            : null;
    }

    /// <summary>
    /// Restricts a document query to the documents visible to the current user.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    public async Task<IQueryable<Document>> FilterVisibleAsync(IQueryable<Document> query, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return query.Where(static _ => false);
        }

        if (IsGuest)
        {
            return await FilterAdmittedAsync(query, userId, cancellationToken);
        }

        var scope = await GetUnitScopeAsync(cancellationToken);
        if (scope is null)
        {
            return query;
        }

        var sent = SentRoutes(db).Where(s => s.UserId == userId).Select(static s => s.DocumentId);
        var stoodIn = SubstituteSteps(userId).Select(static s => s.DocumentId);

        // A round of acquaintance opens its document to the people it asks, with the annexes read together with it.
        var acquainted = AcquaintedEntries(userId).Select(static e => e.DocumentId);

        // A resolution stands on the main document and opens its annexes with it, those that were sent.
        var resolved = ResolutionPartsOf(userId).Select(static a => a.Resolution!.DocumentId);

        // Whoever is responsible for a completed contract opens it with its annexes: they are reminded of its end.
        var kept = KeptContracts(userId).Select(static t => t.DocumentId);

        // A citizen's appeal opens its received documents, with their annexes, to its executor.
        var appealed = AppealFilesOf(userId).Select(static f => f.DocumentId);
        if (scope.Count > 0)
        {
            var units = scope.ToList();
            return query.Where(d => d.AuthorId == userId || sent.Contains(d.Id) || stoodIn.Contains(d.Id) || units.Contains(d.OrganizationUnitId)
                || acquainted.Contains(d.Id) || (d.PackageId != null && acquainted.Contains(d.PackageId.Value))
                || (d.SubmittedAt != null && resolved.Contains(d.PackageId ?? d.Id))
                || kept.Contains(d.Id) || (d.PackageId != null && kept.Contains(d.PackageId.Value))
                || appealed.Contains(d.PackageId ?? d.Id));
        }

        return query.Where(d => d.AuthorId == userId || sent.Contains(d.Id) || stoodIn.Contains(d.Id)
            || acquainted.Contains(d.Id) || (d.PackageId != null && acquainted.Contains(d.PackageId.Value))
            || (d.SubmittedAt != null && resolved.Contains(d.PackageId ?? d.Id))
            || kept.Contains(d.Id) || (d.PackageId != null && kept.Contains(d.PackageId.Value))
            || appealed.Contains(d.PackageId ?? d.Id));
    }

    /// <summary>
    /// The parts of the current user in resolutions that open their documents to them (<see cref="ResolutionParts.Of"/>);
    /// none for a guest.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The parts.</returns>
    public IQueryable<ResolutionAssignee> ResolutionPartsOf(Guid userId)
    {
        var parts = ResolutionParts.Of(db, userId, DeadlineRules.DayOf(timeProvider.GetUtcNow()));
        return IsGuest ? parts.Where(static _ => false) : parts;
    }

    /// <summary>
    /// The received documents of the citizens' appeals a person carries out, themselves or for an absent colleague; none for
    /// a guest.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <returns>The links of the documents.</returns>
    public IQueryable<AppealFile> AppealFilesOf(Guid userId)
    {
        var files = AppealGround.FilesOf(db, userId, DeadlineRules.DayOf(timeProvider.GetUtcNow()));
        return IsGuest ? files.Where(static _ => false) : files;
    }

    /// <summary>
    /// The steps of others the current user sees as their substitute (<see cref="ActiveAbsences.StepsOf"/>); none for a
    /// guest.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The steps.</returns>
    public IQueryable<DocumentSigner> SubstituteSteps(Guid userId)
    {
        var steps = ActiveAbsences.StepsOf(db, userId, DeadlineRules.DayOf(timeProvider.GetUtcNow()));
        return IsGuest ? steps.Where(static _ => false) : steps;
    }

    /// <summary>
    /// The steps documents wait for the current user to decide now: their own, and those of the absent colleagues they
    /// stand in for.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The steps.</returns>
    public IQueryable<DocumentSigner> AwaitedStepsOf(Guid userId)
    {
        var steps = ActiveAbsences.AwaitedSteps(db);
        if (IsGuest)
        {
            return steps.Where(s => s.UserId == userId);
        }

        var absent = ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow())).Where(a => a.SubstituteId == userId).Select(static a => a.MemberId);
        return steps.Where(s => s.UserId == userId || absent.Contains(s.UserId));
    }

    /// <summary>
    /// The places of the current user in rounds of acquaintance that open a document to them
    /// (<see cref="AcquaintanceGround.EntriesOpening"/>); none for a guest, whom no round names.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The places.</returns>
    public IQueryable<AcquaintanceEntry> AcquaintedEntries(Guid userId)
    {
        var entries = AcquaintanceGround.EntriesOpening(db, userId);
        return IsGuest ? entries.Where(static _ => false) : entries;
    }

    /// <summary>
    /// The completed contracts the current user is responsible for (<see cref="ContractGround.KeptBy"/>); none for a guest.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The cards.</returns>
    public IQueryable<ContractTerms> KeptContracts(Guid userId)
    {
        var contracts = ContractGround.KeptBy(db, userId);
        return IsGuest ? contracts.Where(static _ => false) : contracts;
    }

    /// <summary>
    /// The open rounds of acquaintance that wait for the current user; none for a guest.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The rounds.</returns>
    public IQueryable<AcquaintanceRound> AwaitedRoundsOf(Guid userId)
    {
        var rounds = AcquaintanceGround.RoundsAwaiting(db, userId);
        return IsGuest ? rounds.Where(static _ => false) : rounds;
    }

    /// <summary>
    /// The version of a visible document its texts, route and file are shown to the current user from: the one last sent to
    /// the signers while the author corrects it, unless the user is the author or sees the documents of its unit (who read
    /// drafts too).
    /// </summary>
    /// <param name="document">The document with its <see cref="Document.SentVersion"/> loaded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sent version, or <see langword="null"/> for the document as it is.</returns>
    public async Task<SentVersion?> FindShownVersionAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SentVersion is not { } sent || (!IsGuest && document.AuthorId == currentUser.Id))
        {
            return null;
        }

        var scope = await GetUnitScopeAsync(cancellationToken);
        return scope is null || scope.Contains(document.OrganizationUnitId) ? null : sent;
    }

    /// <summary>
    /// Whether the current user sees every document of the organization as it is, drafts included.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    public async Task<bool> SeesEverythingAsync(CancellationToken cancellationToken) => await GetUnitScopeAsync(cancellationToken) is null;

    /// <summary>
    /// The documents being corrected whose current texts, route and file are not the current user's to see: a list shows
    /// their <see cref="Document.SentVersion"/> instead (the rule of <see cref="FindShownVersionAsync"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifiers (visible to the user or not).</returns>
    public async Task<IQueryable<Guid>> GetWithheldAsync(CancellationToken cancellationToken)
    {
        var corrected = db.Documents.AsNoTracking().Where(static d => d.SentVersion != null);
        var scope = await GetUnitScopeAsync(cancellationToken);
        if (scope is null)
        {
            corrected = corrected.Where(static _ => false);
        }
        else if (scope.Count > 0)
        {
            var units = scope.ToList();
            corrected = corrected.Where(d => !units.Contains(d.OrganizationUnitId));
        }

        if (!IsGuest && currentUser.Id is { } me)
        {
            corrected = corrected.Where(d => d.AuthorId != me);
        }

        return corrected.Select(static d => d.Id);
    }

    /// <summary>
    /// The documents a guest was admitted to: those sent to them for signing by a member who put them on the route after they left the
    /// organization when they once worked there.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="userId">The guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    private async Task<IQueryable<Document>> FilterAdmittedAsync(IQueryable<Document> query, Guid userId, CancellationToken cancellationToken)
    {
        var left = await db.Members.AsNoTracking().Where(m => m.Id == userId).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken);
        var routes = SentRoutes(db).Where(s => s.UserId == userId);
        if (left is { } since)
        {
            routes = routes.Where(s => s.AdmittedAt > since);
        }

        var sent = routes.Select(static s => s.DocumentId);
        return query.Where(d => sent.Contains(d.Id));
    }
}
