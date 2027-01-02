using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The timeline of a deal room: what happened to the room itself, and of its documents what their participants are told
/// (<see cref="HistoryTimeline"/>), since the document is in the room. A member reads only what happened since they
/// joined. It tells that something happened, never what was written.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class DealRoomTimeline(OrganizationDbContext db, DocumentVisibility visibility)
{
    /// <summary>
    /// How many events of the room, and how many audit entries of its documents, a page is made of: the newest ones.
    /// </summary>
    public const int MaxShown = 2_000;

    /// <summary>
    /// Reads the lines, the newest first.
    /// </summary>
    /// <param name="view">The room as the user sees it.</param>
    /// <param name="limit">How many events of the room and entries of the documents to read at most; <see langword="null"/>
    /// for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines, and whether older ones were left out.</returns>
    public Task<(IReadOnlyList<DealRoomTimelineItemDto> Items, bool IsTruncated)> ReadAsync(DealRoomView view, int? limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        return ModelRules.InSnapshotAsync(db, ct => ReadPartsAsync(view, limit, ct), cancellationToken);
    }

    /// <summary>
    /// The first rows of a query, with one more that tells there are others.
    /// </summary>
    /// <typeparam name="T">The type of a row.</typeparam>
    /// <param name="rows">The rows in their order.</param>
    /// <param name="limit">How many.</param>
    /// <returns>The query.</returns>
    private static IQueryable<T> Cut<T>(IQueryable<T> rows, int? limit) => limit is { } most ? rows.Take(most + 1) : rows;

    /// <summary>
    /// Reads the events of the room and of its documents, and names everybody in them.
    /// </summary>
    /// <param name="view">The room as the user sees it.</param>
    /// <param name="limit">How many of each to read at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines, and whether older ones were left out.</returns>
    private async Task<(IReadOnlyList<DealRoomTimelineItemDto> Items, bool IsTruncated)> ReadPartsAsync(DealRoomView view, int? limit, CancellationToken cancellationToken)
    {
        var roomId = view.Room.Id;
        var since = view.Place?.JoinedAt ?? DateTimeOffset.MinValue;
        var events = await Cut(
            db.DealRoomEvents.AsNoTracking()
                .Where(e => e.RoomId == roomId && e.Moment >= since)
                .OrderByDescending(static e => e.Moment)
                .ThenByDescending(static e => e.Id),
            limit).ToListAsync(cancellationToken);
        var held = await db.DealRoomDocuments.AsNoTracking().Where(d => d.RoomId == roomId).ToDictionaryAsync(static d => d.DocumentId, static d => d.AddedAt, cancellationToken);

        // The documents the events name may have left the room since: one the user does not see is not named.
        var named = events.Select(static e => e.DocumentId).OfType<Guid>().Concat(held.Keys).Distinct().ToList();
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var seen = await (await visibility.FindAmongAsync(named, cancellationToken))
            .Select(d => new SeenDocument(d.Id, d.RegistrationNumber, withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title))
            .ToDictionaryAsync(static d => d.Id, cancellationToken);
        var (histories, invited, isCut) = await ReadHistoriesAsync(held.Where(d => seen.ContainsKey(d.Key)).ToDictionary(static d => d.Key, d => d.Value > since ? d.Value : since), limit, cancellationToken);
        var people = await ReadPeopleAsync(
            events.SelectMany(static e => new[] { e.ActorId, e.PersonId }).Concat(histories.SelectMany(static h => new[] { h.Happened.ActorId, h.Happened.OnBehalfOf })).OfType<Guid>(),
            cancellationToken);
        foreach (var (id, name) in invited)
        {
            people[id] = new UserRefDto(id, name, null);
        }

        UserRefDto? Of(Guid? person) => person is { } id ? people.GetValueOrDefault(id) : null;
        SeenDocument? Seen(Guid? document) => document is { } id ? seen.GetValueOrDefault(id) : null;
        var isTruncated = isCut || (limit is { } most && events.Count > most);

        // That a document nobody sent was put into the room is the leads' to know, as in the list of its documents.
        var ofRoom = events
            .Take(limit ?? int.MaxValue)
            .Where(e => e.Kind != DealRoomEventKind.DocumentAdded || view.MayLead || Seen(e.DocumentId) is not null)
            .Select(e => (Document: Seen(e.DocumentId), Event: e))
            .Select(e => new DealRoomTimelineItemDto(
                e.Event.Moment, e.Event.Kind, null, Of(e.Event.ActorId), null, Of(e.Event.PersonId), e.Document?.Id, e.Document?.RegistrationNumber, e.Document?.Title, e.Event.Subject));
        var ofDocuments = histories.Select(h => new DealRoomTimelineItemDto(
            h.Happened.Moment, null, h.Happened.Type, Of(h.Happened.ActorId), Of(h.Happened.OnBehalfOf)?.FullName, null, h.DocumentId, seen[h.DocumentId].RegistrationNumber, seen[h.DocumentId].Title, null));

        // The sort keeps the order of what happened at one moment: the room's events as they were written, the later first
        // (a room is created before its first member is added), then what happened to its documents.
        return ([.. ofRoom.Concat(ofDocuments).OrderByDescending(static i => i.Moment)], isTruncated);
    }

    /// <summary>
    /// Reads what the participants of documents are told of them.
    /// </summary>
    /// <param name="documents">The documents, each with the moment since which its events are told.</param>
    /// <param name="limit">How many audit entries to read at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The events, the names of the people without an account, and whether entries were left out.</returns>
    private async Task<(List<(Guid DocumentId, HistoryEvent Happened)> Events, Dictionary<Guid, string> Invited, bool IsCut)> ReadHistoriesAsync(
        Dictionary<Guid, DateTimeOffset> documents,
        int? limit,
        CancellationToken cancellationToken)
    {
        if (documents.Count == 0)
        {
            return ([], [], false);
        }

        var ids = documents.Keys.ToList();
        var loaded = await db.Documents
            .AsNoTracking()
            .AsSplitQuery()
            .Include(static d => d.Signers)
            .Include(static d => d.Signatures)
            .Include(static d => d.AnnulledSignatures)
            .Include(static d => d.Refusals)
            .Include(static d => d.SentVersion)
            .Where(d => ids.Contains(d.Id))
            .ToListAsync(cancellationToken);
        var entityIds = ids.ConvertAll(static id => id.ToString());
        var earliest = documents.Values.Min();
        var entries = await Cut(
            db.AuditEntries.AsNoTracking()
                .Where(e => e.EntityType == nameof(Document) && entityIds.Contains(e.EntityId!) && HistoryTimeline.RoomActions.Contains(e.Action) && e.OccurredAt >= earliest)
                .OrderByDescending(static e => e.OccurredAt)
                .ThenByDescending(static e => e.Id),
            limit)
            .Select(static e => new { e.EntityId, Entry = new HistoryEntry(e.Action, e.OccurredAt, e.UserId, HistoryTimeline.WithChanges.Contains(e.Action) ? e.Changes : null) })
            .ToListAsync(cancellationToken);
        var byDocument = entries.Take(limit ?? int.MaxValue).ToLookup(static e => e.EntityId, static e => e.Entry);
        List<(Guid DocumentId, HistoryEvent Happened)> events = [];
        Dictionary<Guid, string> invited = [];
        foreach (var document in loaded)
        {
            var told = HistoryTimeline.Of(document, [.. byDocument[document.Id.ToString()]], documents[document.Id], [], null);
            events.AddRange(told.Where(static e => HistoryTimeline.IsForRoom(e.Type)).Select(e => (document.Id, e)));
            foreach (var (id, name) in HistoryTimeline.InvitedNames(document))
            {
                invited[id] = name;
            }
        }

        return (events, invited, limit is { } most && entries.Count > most);
    }

    /// <summary>
    /// Names people by their profiles, so one whose data was erased is not named.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people by their identifiers.</returns>
    private Task<Dictionary<Guid, UserRefDto>> ReadPeopleAsync(IEnumerable<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.Distinct().ToList();
        return db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(static m => new UserRefDto(m.Id, m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty), m.PhotoId))
            .ToDictionaryAsync(static m => m.Id, cancellationToken);
    }

    /// <summary>
    /// A document the user sees, as it is named to them.
    /// </summary>
    /// <param name="Id">The document.</param>
    /// <param name="RegistrationNumber">Its number.</param>
    /// <param name="Title">Its title.</param>
    private sealed record SeenDocument(Guid Id, string? RegistrationNumber, string Title);
}
