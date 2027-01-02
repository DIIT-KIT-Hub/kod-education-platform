using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Register.Services;

/// <summary>
/// Filters and sorts the document register, for the list and its export alike (scoped). The filters only narrow what
/// <see cref="DocumentVisibility"/> shows, and a document being corrected is found, filtered and sorted for its signers by
/// what they were sent (review R2-C02).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the hierarchy of the units).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="textSearch">Searches the texts of the documents.</param>
/// <param name="wordForms">The forms of Ukrainian words.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentRegister(
    OrganizationDbContext db,
    Catalog catalog,
    ICurrentUser currentUser,
    DocumentVisibility visibility,
    DocumentTextSearch textSearch,
    IWordForms wordForms,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The earliest day a filter goes by; an earlier one is the same as none (nothing is older, and the arithmetic of the
    /// time zone stays far from the ends of the calendar).
    /// </summary>
    private static readonly DateOnly EarliestDay = new(2000, 1, 1);

    /// <summary>
    /// The latest day a filter goes by; a later one is the same as none.
    /// </summary>
    private static readonly DateOnly LatestDay = new(2200, 1, 1);

    /// <summary>
    /// The refusal of a filter or an export a guest asks for: they see only the documents sent to them.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotForGuests() => Error.Forbidden(Texts.T("Ця дія доступна лише працівникам організації."));

    /// <summary>
    /// Finds the documents of a request.
    /// </summary>
    /// <param name="request">The scope, the filters and the sorting (the paging is the caller's).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents, or the refusal.</returns>
    public async Task<Result<DocumentRegisterRows>> FindAsync(ListDocumentsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        // The people, the units and the counterparties of the organization are nothing a guest may ask about, not even by the number of rows an
        // identifier leaves. Nor do they search the texts.
        if (visibility.IsGuest && (request.Content == true || request.AuthorId is not null || request.UnitId is not null || request.ParticipantId is not null || request.CounterpartyId is not null || request.CaseFileId is not null))
        {
            return NotForGuests();
        }

        // Every section is a part of what the user sees: a former member who came back as a guest finds none of the
        // documents they authored or signed while they worked here (review R2-T01).
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);

        // What is searched is what the user sees, the annexes too: one is found through its main document's row.
        var terms = request.Content == true ? SearchTerms.Parse(request.Search, wordForms) : null;
        var matches = terms is null ? null : textSearch.Find(documents, withheld, terms, ownRows: request.ShowAnnexes == true);

        // An annex has no row of its own unless it is asked for: its main document stands for the whole package.
        if (request.ShowAnnexes != true)
        {
            documents = documents.Where(static d => d.PackageId == null);
        }

        // Only leaves out what the person sees anyway, so the answer tells nothing of a document they do not see.
        if (request.Exclude is { Length: > 0 } excluded)
        {
            documents = documents.Where(d => !excluded.Contains(d.Id));
        }

        documents = InScope(documents, request, me);
        documents = CreatedWithin(documents, request.CreatedFrom, request.CreatedTo);
        if (request.TypeId is { } type)
        {
            documents = documents.Where(d => (d.DocumentTypeId == type && !withheld.Contains(d.Id)) || (d.SentVersion!.DocumentTypeId == type && withheld.Contains(d.Id)));
        }

        if (request.Origin is { } origin)
        {
            documents = documents.Where(d => d.Origin == origin);
        }

        // The column compares without regard to case (citext), so the parameter needs no other form.
        foreach (var tag in (request.Tags ?? []).Where(static t => !string.IsNullOrWhiteSpace(t)).Select(static t => t.Trim()).Take(DocumentTag.MaxPerDocument))
        {
            documents = documents.Where(d => (d.Tags.Any(t => t.Tag == tag) && !withheld.Contains(d.Id)) || (d.SentVersion!.Tags.Any(t => t.Tag == tag) && withheld.Contains(d.Id)));
        }

        if (request.CounterpartyId is { } counterparty)
        {
            documents = documents.Where(d => (d.Counterparties.Any(c => c.CounterpartyId == counterparty) && !withheld.Contains(d.Id))
                || (d.SentVersion!.Counterparties.Any(c => c.CounterpartyId == counterparty) && withheld.Contains(d.Id)));
        }

        if (request.CaseFileId is { } caseFile)
        {
            documents = documents.Where(d => d.CaseFileId == caseFile);
        }

        if (request.AuthorId is { } author)
        {
            documents = documents.Where(d => d.AuthorId == author);
        }

        if (request.UnitId is { } unit)
        {
            var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
            var units = hierarchy.WithDescendants([unit]).ToList();
            documents = documents.Where(d => (units.Contains(d.OrganizationUnitId) && !withheld.Contains(d.Id)) || (units.Contains(d.SentVersion!.OrganizationUnitId) && withheld.Contains(d.Id)));
        }

        if (request.ParticipantId is { } participant)
        {
            var routes = db.DocumentSigners.Where(s => s.UserId == participant).Select(static s => s.DocumentId);
            var sent = db.SentVersions.Where(v => v.Signers.Any(s => s.UserId == participant)).Select(static v => v.DocumentId);
            documents = documents.Where(d => (routes.Contains(d.Id) && !withheld.Contains(d.Id)) || (sent.Contains(d.Id) && withheld.Contains(d.Id)));
        }

        if (request.Overdue == true)
        {
            var now = timeProvider.GetUtcNow();
            var all = db.Documents;
            documents = documents.Where(d => d.Status == DocumentStatus.InSigning
                && (d.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt < now)
                    || d.InvitedSigners.Any(i => i.Status == SignerStatus.Pending && i.DueAt < now)
                    || all.Any(a => a.PackageId == d.Id && a.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt < now))));
        }

        if (request.WithMyResolutions == true)
        {
            // Nothing is asked of a guest by a resolution.
            var resolved = ResolutionParts.AwaitedFrom(db, me, DeadlineRules.DayOf(timeProvider.GetUtcNow())).Select(static a => a.Resolution!.DocumentId);
            documents = visibility.IsGuest ? documents.Where(static _ => false) : documents.Where(d => resolved.Contains(d.Id));
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            if (matches is not null)
            {
                // Read once for the whole query: a subquery that names no row of the list.
                var found = matches.Select(static m => m.RowId);
                documents = documents.Where(d => found.Contains(d.Id)
                    || EF.Functions.ILike(d.RegistrationNumber!, pattern, SearchPattern.Escape)
                    || (EF.Functions.ILike(d.Title, pattern, SearchPattern.Escape) && !withheld.Contains(d.Id))
                    || (EF.Functions.ILike(d.SentVersion!.Title, pattern, SearchPattern.Escape) && withheld.Contains(d.Id)));
            }
            else
            {
                documents = await visibility.SeesEverythingAsync(cancellationToken)
                    ? documents.Where(d => EF.Functions.ILike(d.Title, pattern, SearchPattern.Escape) || EF.Functions.ILike(d.RegistrationNumber!, pattern, SearchPattern.Escape))
                    : documents.Where(d => EF.Functions.ILike(d.RegistrationNumber!, pattern, SearchPattern.Escape)
                        || (EF.Functions.ILike(d.Title, pattern, SearchPattern.Escape) && !withheld.Contains(d.Id))
                        || (EF.Functions.ILike(d.SentVersion!.Title, pattern, SearchPattern.Escape) && withheld.Contains(d.Id)));
            }
        }

        var sorted = (request.SortBy switch
        {
            "number" => documents.OrderByDirection(static d => d.RegistrationNumber, request.IsDescending),
            "title" => documents.OrderByDirection(d => withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, request.IsDescending),
            "status" => ByStatus(documents, request.Scope == DocumentScope.Archive, request.IsDescending),
            "signatures" => BySignatures(documents, withheld, request.IsDescending),
            "author" => documents.OrderByDirection(static d => d.Author!.LastName + " " + d.Author.FirstName, request.IsDescending),
            "created" => documents.OrderByDirection(static d => d.CreatedAt, request.IsDescending),
            "due" => ByDeadline(documents, visibility.AwaitedRoundsOf(me), request.IsDescending),
            null when matches is not null => ByRelevance(documents, matches, request.ShowAnnexes == true),
            _ => documents.OrderByDescending(static d => d.CreatedAt),
        }).ThenById();
        return new DocumentRegisterRows(sorted, withheld, matches, terms);
    }

    /// <summary>
    /// Reads the tags of documents the register found, as the user sees each of them.
    /// </summary>
    /// <param name="documentIds">The documents of a page or a file.</param>
    /// <param name="withheld">The documents shown as they were last sent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tags of each document in the alphabetical order.</returns>
    public async Task<ILookup<Guid, string>> GetTagsAsync(IReadOnlyCollection<Guid> documentIds, IQueryable<Guid> withheld, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0)
        {
            return Array.Empty<(Guid Id, string Tag)>().ToLookup(static t => t.Id, static t => t.Tag);
        }

        var tags = await db.DocumentTags.AsNoTracking()
            .Where(t => documentIds.Contains(t.DocumentId) && !withheld.Contains(t.DocumentId))
            .Select(static t => new { t.DocumentId, t.Tag })
            .ToListAsync(cancellationToken);
        tags.AddRange(await db.SentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.DocumentId) && withheld.Contains(v.DocumentId))
            .SelectMany(static v => v.Tags, static (v, t) => new { v.DocumentId, t.Tag })
            .ToListAsync(cancellationToken));
        return tags.OrderBy(static t => t.Tag, StringComparer.CurrentCultureIgnoreCase).ToLookup(static t => t.DocumentId, static t => t.Tag);
    }

    /// <summary>
    /// Reads the names of the counterparties of documents the register found, as the user sees each of them (never asked for
    /// a guest).
    /// </summary>
    /// <param name="documentIds">The documents of a file.</param>
    /// <param name="withheld">The documents shown as they were last sent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names of each document's counterparties in the alphabetical order.</returns>
    public async Task<ILookup<Guid, string>> GetCounterpartiesAsync(IReadOnlyCollection<Guid> documentIds, IQueryable<Guid> withheld, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0 || visibility.IsGuest)
        {
            return Array.Empty<(Guid Id, string Name)>().ToLookup(static c => c.Id, static c => c.Name);
        }

        var names = await db.DocumentCounterparties.AsNoTracking()
            .Where(c => documentIds.Contains(c.DocumentId) && !withheld.Contains(c.DocumentId))
            .Select(static c => new { c.DocumentId, c.Counterparty!.Name })
            .ToListAsync(cancellationToken);
        names.AddRange(await db.SentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.DocumentId) && withheld.Contains(v.DocumentId))
            .SelectMany(static v => v.Counterparties, static (v, c) => new { v.DocumentId, c.Counterparty!.Name })
            .ToListAsync(cancellationToken));
        return names.OrderBy(static c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToLookup(static c => c.DocumentId, static c => c.Name);
    }

    /// <summary>
    /// Restricts the documents to those registered on the given Kyiv days.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day (it belongs to the period).</param>
    /// <returns>The restricted query.</returns>
    private static IQueryable<Document> CreatedWithin(IQueryable<Document> documents, DateOnly? from, DateOnly? to)
    {
        if (from is { } first && first > EarliestDay)
        {
            var start = KyivTime.StartOfDay(first > LatestDay ? LatestDay : first);
            documents = documents.Where(d => d.CreatedAt >= start);
        }

        if (to is { } last && last < LatestDay)
        {
            var end = KyivTime.StartOfDay((last < EarliestDay ? EarliestDay : last).AddDays(1));
            documents = documents.Where(d => d.CreatedAt < end);
        }

        return documents;
    }

    /// <summary>
    /// Sorts the documents by how well their texts match, a document by the best of its package; those found by the title or
    /// the number alone come after them, the newest first.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="matches">The texts that match.</param>
    /// <param name="ownRows">Whether annexes have rows of their own.</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<Document> ByRelevance(IQueryable<Document> documents, IQueryable<TextMatch> matches, bool ownRows)
    {
        var ranked = ownRows
            ? documents.OrderByDescending(d => matches.Where(m => m.DocumentId == d.Id).Max(static m => (float?)m.Rank) ?? 0f)
            : documents.OrderByDescending(d => matches.Where(m => m.DocumentId == d.Id || m.PackageId == d.Id).Max(static m => (float?)m.Rank) ?? 0f);
        return ranked.ThenByDescending(static d => d.CreatedAt);
    }

    /// <summary>
    /// Sorts the documents by their state, in the order a document passes through them: the states are stored by their names,
    /// whose alphabet says nothing. The archive shows the state a document had before, so it is sorted by that one.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="archive">Whether they are listed in the archive.</param>
    /// <param name="descending">Whether the last state comes first.</param>
    /// <returns>The sorted query.</returns>
    private static IOrderedQueryable<Document> ByStatus(IQueryable<Document> documents, bool archive, bool descending)
        => archive
            ? documents.OrderByDirection(
                static d => d.ArchivedFrom == DocumentStatus.Draft ? 0 : d.ArchivedFrom == DocumentStatus.InSigning ? 1 : d.ArchivedFrom == DocumentStatus.Rejected ? 2 : d.ArchivedFrom == DocumentStatus.Approved ? 3 : d.ArchivedFrom == DocumentStatus.Signed ? 4 : d.ArchivedFrom == DocumentStatus.Annulled ? 5 : 6,
                descending)
            : documents.OrderByDirection(
                static d => d.Status == DocumentStatus.Draft ? 0 : d.Status == DocumentStatus.InSigning ? 1 : d.Status == DocumentStatus.Rejected ? 2 : d.Status == DocumentStatus.Approved ? 3 : d.Status == DocumentStatus.Signed ? 4 : d.Status == DocumentStatus.Annulled ? 5 : 6,
                descending);

    /// <summary>
    /// Sorts the documents by the number of the participants who have acted, counted as the list shows it: of a document being
    /// corrected, on the route that was sent. An imported document has no route of its own and comes last.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="withheld">The documents shown as they were last sent.</param>
    /// <param name="descending">Whether the greatest number comes first.</param>
    /// <returns>The sorted query.</returns>
    private IOrderedQueryable<Document> BySignatures(IQueryable<Document> documents, IQueryable<Guid> withheld, bool descending)
    {
        var all = db.Documents;
        Expression<Func<Document, int>> acted = d => withheld.Contains(d.Id)
            ? d.SentVersion!.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged)
                + d.SentVersion.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed)
            : d.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed) + d.Signers.Count(s => (s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved || s.Status == SignerStatus.Acknowledged)
                && !all.Any(a => a.PackageId == d.Id && a.Signers.Any(o => o.UserId == s.UserId && o.Status == SignerStatus.Pending)));
        var routed = documents.OrderBy(static d => d.Origin == DocumentOrigin.Imported);
        return (descending ? routed.ThenByDescending(acted) : routed.ThenBy(acted)).ThenByDescending(static d => d.CreatedAt);
    }

    /// <summary>
    /// Sorts the documents by the deadline of those they, or their annexes, wait for now. The ones without a deadline come
    /// last whatever the direction, the newest first.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="rounds">The rounds of acquaintance that wait for the user.</param>
    /// <param name="descending">Whether the latest deadline comes first.</param>
    /// <returns>The sorted query.</returns>
    private IOrderedQueryable<Document> ByDeadline(IQueryable<Document> documents, IQueryable<AcquaintanceRound> rounds, bool descending)
    {
        var all = db.Documents;
        var dated = documents.OrderByDescending(d => d.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt != null)
            || d.InvitedSigners.Any(i => i.Status == SignerStatus.Pending && i.DueAt != null)
            || all.Any(a => a.PackageId == d.Id && a.Signers.Any(s => s.Status == SignerStatus.Pending && s.DueAt != null))
            || rounds.Any(r => r.DocumentId == d.Id && r.DueAt != null));
        var sorted = descending
            ? dated.ThenByDescending(d => d.Signers.Where(s => s.Status == SignerStatus.Pending).Select(s => s.DueAt)
                    .Concat(d.InvitedSigners.Where(i => i.Status == SignerStatus.Pending).Select(i => i.DueAt))
                    .Min()
                ?? all.Where(a => a.PackageId == d.Id).SelectMany(a => a.Signers).Where(s => s.Status == SignerStatus.Pending).Min(s => s.DueAt)
                ?? rounds.Where(r => r.DocumentId == d.Id).Min(r => r.DueAt))
            : dated.ThenBy(d => d.Signers.Where(s => s.Status == SignerStatus.Pending).Select(s => s.DueAt)
                    .Concat(d.InvitedSigners.Where(i => i.Status == SignerStatus.Pending).Select(i => i.DueAt))
                    .Min()
                ?? all.Where(a => a.PackageId == d.Id).SelectMany(a => a.Signers).Where(s => s.Status == SignerStatus.Pending).Min(s => s.DueAt)
                ?? rounds.Where(r => r.DocumentId == d.Id).Min(r => r.DueAt));
        return sorted.ThenByDescending(static d => d.CreatedAt);
    }

    /// <summary>
    /// Restricts the documents to a section of the register, a state and those the user signed this month.
    /// </summary>
    /// <param name="documents">The documents the user sees.</param>
    /// <param name="request">The request.</param>
    /// <param name="me">The current user.</param>
    /// <returns>The restricted query.</returns>
    private IQueryable<Document> InScope(IQueryable<Document> documents, ListDocumentsQuery request, Guid me)
    {
        // A document waits for a person while any document of its package does, for them or for somebody they stand in for.
        // What a substitute did in another's place is theirs here, and not the absent person's.
        var all = db.Documents;
        var awaited = visibility.AwaitedStepsOf(me).Select(static s => s.DocumentId);
        var acquaintance = visibility.AwaitedRoundsOf(me).Select(static r => r.DocumentId);
        documents = request.Scope switch
        {
            DocumentScope.AwaitingMe => documents.Where(d => awaited.Contains(d.Id) || all.Any(a => a.PackageId == d.Id && awaited.Contains(a.Id)) || acquaintance.Contains(d.Id)),
            DocumentScope.Authored => documents.Where(d => d.AuthorId == me),
            DocumentScope.Involved => documents.Where(d => awaited.Contains(d.Id) || d.Signers.Any(s => s.UserId == me || (s.ActedById == me && s.Status != SignerStatus.Superseded))),
            DocumentScope.SignedByMe => documents.Where(d => d.Signers.Any(s => (s.ActedById ?? s.UserId) == me && s.Status == SignerStatus.Signed)),
            DocumentScope.Archive => documents.Where(static d => d.Status == DocumentStatus.Archived),
            _ => documents,
        };

        // The archive is a section of its own: a working list leaves its documents out, unless they are asked for by
        // their state, by the case they lie in or counted among those signed this month (the home page counts every signature but those of annulled documents).
        if (request.Scope != DocumentScope.Archive && request.Status != DocumentStatus.Archived && request.SignedThisMonth != true && request.CaseFileId is null)
        {
            documents = documents.Where(static d => d.Status != DocumentStatus.Archived);
        }

        if (request.Status is { } status)
        {
            documents = documents.Where(d => d.Status == status);
        }

        if (request.SignedThisMonth == true)
        {
            var monthStart = KyivTime.StartOfMonth(timeProvider.GetUtcNow());
            documents = documents
                .Where(static d => d.AnnulledAt == null)
                .Where(d => d.Signers.Any(s => (s.ActedById ?? s.UserId) == me && s.Status == SignerStatus.Signed && s.DecidedAt >= monthStart));
        }

        return documents;
    }
}
