using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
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
/// do. A deal room opens its documents to its members for reading (<see cref="DealtGround"/>). A guest — a person of
/// another organization, or one who left this one — sees only the documents a member sent them for signing and those of
/// the deal rooms a member let them into, and of a
/// former member only since they left (<see cref="DocumentSigner.AdmittedAt"/> after <c>Member.LeftAt</c>): never what
/// they authored or signed while they worked there (review R2-T01). Whoever sees a document only as a participant of its route, or in a deal room, sees what
/// they were sent: while the author corrects one that came back, its <see cref="SentVersion"/>
/// (<see cref="FindShownVersionAsync"/>, <see cref="GetWithheldAsync"/>; review R2-C02). Every ground is a set of
/// identifiers of its own, and what the user sees is their union (<see cref="GroundsOf"/>).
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
    /// Restricts a document query to the documents visible to the current user. Meant for a query that may reach the whole
    /// table: a few known documents are asked for by <see cref="FindAmongAsync"/>.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    public Task<IQueryable<Document>> FilterVisibleAsync(IQueryable<Document> query, CancellationToken cancellationToken)
        => RestrictAsync(query, static ground => ground, cancellationToken);

    /// <summary>
    /// Those of a few known documents the current user sees, by the very rule of <see cref="FilterVisibleAsync"/>: every
    /// ground is asked only about them, so a check of one document gathers none of the others.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query of the visible ones.</returns>
    public Task<IQueryable<Document>> FindAmongAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var among = ids.ToList();
        return RestrictAsync(
            db.Documents.AsNoTracking().Where(d => among.Contains(d.Id)),
            ground => ground.Where(id => among.Contains(id)),
            cancellationToken);
    }

    /// <summary>
    /// The annexes of a document the current user sees, asked like <see cref="FindAmongAsync"/>.
    /// </summary>
    /// <param name="mainId">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query of the visible ones.</returns>
    public Task<IQueryable<Document>> FindAnnexesAsync(Guid mainId, CancellationToken cancellationToken)
    {
        var annexes = db.Documents.AsNoTracking().Where(d => d.PackageId == mainId);
        var among = annexes.Select(static d => d.Id);
        return RestrictAsync(annexes, ground => ground.Where(id => among.Contains(id)), cancellationToken);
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
    /// The places of the current user in the deal rooms they may open (<see cref="DealRoomGround.PlacesOf"/>), a guest's
    /// too.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The places.</returns>
    public IQueryable<DealRoomMember> DealPlacesOf(Guid userId) => DealRoomGround.PlacesOf(db, userId, IsGuest);

    /// <summary>
    /// When a guest left the organization, if they once worked here: nothing they were admitted to before counts.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The moment; <see langword="null"/> for whoever works here or never did.</returns>
    public async Task<DateTimeOffset?> FindDepartureAsync(Guid userId, CancellationToken cancellationToken)
        => IsGuest
            ? await db.Members.AsNoTracking().Where(m => m.Id == userId).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken)
            : null;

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
    /// The main documents that something opens together with their annexes. The two are separate sets, since a condition on
    /// "the main document, or the document itself" is one no index answers.
    /// </summary>
    /// <param name="documents">The documents that may be opened.</param>
    /// <param name="opened">The main documents opened; an annex named here opens nothing by itself.</param>
    /// <returns>The identifiers.</returns>
    private static IQueryable<Guid>[] MainWithAnnexes(IQueryable<Document> documents, IQueryable<Guid> opened) =>
    [
        documents.Where(d => d.PackageId == null && opened.Contains(d.Id)).Select(static d => d.Id),
        AnnexesOf(documents, opened),
    ];

    /// <summary>
    /// The annexes of the documents something opens.
    /// </summary>
    /// <param name="documents">The documents that may be opened.</param>
    /// <param name="opened">The documents opened.</param>
    /// <returns>The identifiers.</returns>
    private static IQueryable<Guid> AnnexesOf(IQueryable<Document> documents, IQueryable<Guid> opened)
        => documents.Where(d => d.PackageId != null && opened.Contains(d.PackageId.Value)).Select(static d => d.Id);

    /// <summary>
    /// Restricts a query to the visible documents: those in the union of the grounds. Each ground is a set of identifiers
    /// found by an index of its own, and the documents are then taken by their key; the same grounds as one condition with
    /// "or" made PostgreSQL read the whole table for every page, count and check.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="narrow">Narrows a ground to the documents the query is about (it must keep every one of them).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    private async Task<IQueryable<Document>> RestrictAsync(IQueryable<Document> query, Func<IQueryable<Guid>, IQueryable<Guid>> narrow, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return query.Where(static _ => false);
        }

        if (IsGuest)
        {
            List<IQueryable<Guid>> opened = [await FindAdmittedAsync(userId, cancellationToken), .. DealtGround(userId)];
            var admitted = opened.Select(narrow).Aggregate(static (all, ground) => all.Union(ground));
            return query.Where(d => admitted.Contains(d.Id));
        }

        var scope = await GetUnitScopeAsync(cancellationToken);
        if (scope is null)
        {
            return query;
        }

        var visible = GroundsOf(userId, scope).Select(narrow).Aggregate(static (all, ground) => all.Union(ground));
        return query.Where(d => visible.Contains(d.Id));
    }

    /// <summary>
    /// Every ground on which someone who works here sees a document, a set of identifiers each. A new ground is added here,
    /// begins with what is the person's own (so an index finds it) and never with the documents.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <param name="scope">The units whose documents they see (<see cref="GetUnitScopeAsync"/>).</param>
    /// <returns>The grounds.</returns>
    private List<IQueryable<Guid>> GroundsOf(Guid userId, IReadOnlySet<Guid> scope)
    {
        var documents = db.Documents.AsNoTracking();
        List<IQueryable<Guid>> grounds =
        [
            documents.Where(d => d.AuthorId == userId).Select(static d => d.Id),
            SentRoutes(db).Where(s => s.UserId == userId).Select(static s => s.DocumentId),
            SubstituteSteps(userId).Select(static s => s.DocumentId),
            .. AcquaintedGround(userId),
            .. ResolvedGround(userId),
            .. KeptGround(userId),
            .. AppealedGround(userId),
            .. DealtGround(userId),
        ];
        if (scope.Count > 0)
        {
            var units = scope.ToList();
            grounds.Add(documents.Where(d => units.Contains(d.OrganizationUnitId)).Select(static d => d.Id));
        }

        return grounds;
    }

    /// <summary>
    /// A round of acquaintance opens its document to the people it asks, with the annexes read together with it.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The identifiers.</returns>
    private IQueryable<Guid>[] AcquaintedGround(Guid userId)
    {
        var acquainted = AcquaintedEntries(userId).Select(static e => e.DocumentId);
        return [acquainted, AnnexesOf(db.Documents.AsNoTracking(), acquainted)];
    }

    /// <summary>
    /// A resolution stands on the main document and opens its annexes with it, those that were sent.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The identifiers.</returns>
    private IQueryable<Guid>[] ResolvedGround(Guid userId)
        => MainWithAnnexes(db.Documents.AsNoTracking().Where(static d => d.SubmittedAt != null), ResolutionPartsOf(userId).Select(static a => a.Resolution!.DocumentId));

    /// <summary>
    /// Whoever is responsible for a completed contract opens it with its annexes: they are reminded of its end.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The identifiers.</returns>
    private IQueryable<Guid>[] KeptGround(Guid userId)
    {
        var kept = KeptContracts(userId).Select(static t => t.DocumentId);
        return [kept, AnnexesOf(db.Documents.AsNoTracking(), kept)];
    }

    /// <summary>
    /// A citizen's appeal opens its received documents, with their annexes, to its executor.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The identifiers.</returns>
    private IQueryable<Guid>[] AppealedGround(Guid userId)
        => MainWithAnnexes(db.Documents.AsNoTracking(), AppealFilesOf(userId).Select(static f => f.DocumentId));

    /// <summary>
    /// A deal room opens its documents, with their annexes, to its members: those that left their draft, and a draft only
    /// where the room shows it. The two are sets of their own, as everywhere here.
    /// </summary>
    /// <param name="userId">The current user.</param>
    /// <returns>The identifiers.</returns>
    private IQueryable<Guid>[] DealtGround(Guid userId)
    {
        var documents = db.Documents.AsNoTracking();
        var held = DealPlacesOf(userId).Join(db.Set<DealRoomDocument>(), static m => m.RoomId, static d => d.RoomId, static (_, d) => d);

        // One signed elsewhere or received was never sent and is no draft either.
        var reached = documents.Where(static d => d.SubmittedAt != null
            || (d.Status != DocumentStatus.Draft && (d.Status != DocumentStatus.Archived || d.ArchivedFrom != DocumentStatus.Draft)));
        return
        [
            .. MainWithAnnexes(reached, held.Select(static d => d.DocumentId)),
            .. MainWithAnnexes(documents, held.Where(static d => d.ShowsDraft).Select(static d => d.DocumentId)),
        ];
    }

    /// <summary>
    /// The documents a guest was admitted to: those sent to them for signing by a member who put them on the route after they left the
    /// organization when they once worked there.
    /// </summary>
    /// <param name="userId">The guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifiers.</returns>
    private async Task<IQueryable<Guid>> FindAdmittedAsync(Guid userId, CancellationToken cancellationToken)
    {
        var left = await FindDepartureAsync(userId, cancellationToken);
        var routes = SentRoutes(db).Where(s => s.UserId == userId);
        if (left is { } since)
        {
            routes = routes.Where(s => s.AdmittedAt > since);
        }

        return routes.Select(static s => s.DocumentId);
    }
}
