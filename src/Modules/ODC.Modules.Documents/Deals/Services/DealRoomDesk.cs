using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The rules the slices of the deal rooms share: which rooms the user finds, who changes them and how a change is saved.
/// A member finds the rooms they are in; whoever holds <c>deals.manage</c> also those of the units where a position grants
/// it, without being in them. A room is changed by those who lead it while they hold that permission, and by a keeper of
/// its unit only while nobody leads it any more, so a room never stays without anybody who may change it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DealRoomDesk(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    DocumentVisibility visibility,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The lock of the number of open rooms (<see cref="CountLimits"/>).
    /// </summary>
    public const string RoomsLock = "deal-rooms";

    /// <summary>
    /// The lock of the people of one room: their number, and its last lead.
    /// </summary>
    public const string MembersLock = "deal-room-members";

    /// <summary>
    /// Gets a value indicating whether the user acts in the organization as a guest.
    /// </summary>
    public bool IsGuest => visibility.IsGuest;

    /// <summary>
    /// The error of a room that does not exist for the user.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Угоду не знайдено."));

    /// <summary>
    /// The error of a user who may not change the room.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotLead() => Error.Forbidden(Texts.T("Змінювати угоду можуть лише її ведучі, які мають дозвіл на це."));

    /// <summary>
    /// The error of a change an open room alone takes.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Closed() => Error.Conflict(Texts.T("Угоду закрито, тому додати до неї нічого не можна. Відкрийте її знову."), "deal_room_closed");

    /// <summary>
    /// The error of one open room too many.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooManyRooms() => Error.Validation(Texts.T("В організації вже {0} відкритих угод. Закрийте завершені, щоб відкрити ще одну.", DealRoom.MaxOpen), "deal_room_limit");

    /// <summary>
    /// Narrows rooms to those the user finds.
    /// </summary>
    /// <param name="rooms">The rooms.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public async Task<IQueryable<DealRoom>> FilterVisibleAsync(IQueryable<DealRoom> rooms, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return rooms.Where(static _ => false);
        }

        var mine = DealRoomGround.PlacesOf(db, me, IsGuest).Select(static m => m.RoomId);
        var scope = await GetKeptScopeAsync(cancellationToken);
        if (scope.Units is not { } kept)
        {
            return rooms;
        }

        if (kept.Count == 0)
        {
            return rooms.Where(r => mine.Contains(r.Id));
        }

        var units = kept.ToList();
        return rooms.Where(r => mine.Contains(r.Id) || units.Contains(r.OrganizationUnitId));
    }

    /// <summary>
    /// The units whose deals the user keeps.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope; nothing for a guest and for whoever does not hold the permission.</returns>
    public async Task<AdministrationScope> GetKeptScopeAsync(CancellationToken cancellationToken)
        => IsGuest || !currentUser.Has(Permissions.Deals.Manage)
            ? AdministrationScope.None
            : await accessScope.GetAdministrationScopeAsync(Permissions.Deals.Manage, cancellationToken);

    /// <summary>
    /// Finds a room of the user.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The room, or the error.</returns>
    public async Task<Result<DealRoomView>> FindAsync(Guid roomId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var room = await (await FilterVisibleAsync(db.DealRooms, cancellationToken)).Include(static r => r.Counterparties).FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);
        if (room is null)
        {
            return NotFound();
        }

        var place = await DealRoomGround.PlacesOf(db, me, IsGuest).AsNoTracking().FirstOrDefaultAsync(m => m.RoomId == roomId, cancellationToken);
        return new DealRoomView(room, place, await MayLeadAsync(room, place, cancellationToken), me);
    }

    /// <summary>
    /// Finds a room the user may change.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The room, or the error.</returns>
    public async Task<Result<DealRoomView>> FindToLeadAsync(Guid roomId, CancellationToken cancellationToken)
    {
        var found = await FindAsync(roomId, cancellationToken);
        return found.IsSuccess && !found.Value.MayLead ? CannotLead() : found;
    }

    /// <summary>
    /// Changes something of a room in one transaction that holds a lock of it. The body may run again after a failure of the
    /// connection, so it makes its whole change, and tells nobody before the transaction ended.
    /// </summary>
    /// <param name="lockName">The lock.</param>
    /// <param name="owner">Whose rows are counted under it (the room), or <see langword="null"/> for the whole organization.</param>
    /// <param name="change">The change, which saves itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public Task<Result> ChangeAsync(string lockName, Guid? owner, Func<CancellationToken, Task<Result>> change, CancellationToken cancellationToken)
        => DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync<Result>(
            db,
            async ct =>
            {
                db.DiscardChanges();
                audit.Discard();
                await CountLimits.LockAsync(db, lockName, owner, ct);
                return await change(ct);
            },
            cancellationToken));

    /// <summary>
    /// Adds a line to the timeline of a room.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="actorId">Who did it, or <see langword="null"/> for the cabinet itself.</param>
    /// <param name="personId">The person it is about.</param>
    /// <param name="documentId">The document it is about.</param>
    /// <returns>The line.</returns>
    public DealRoomEvent Record(Guid roomId, DealRoomEventKind kind, Guid? actorId, Guid? personId = null, Guid? documentId = null)
    {
        var line = new DealRoomEvent(roomId, kind, actorId, timeProvider.GetUtcNow()) { PersonId = personId, DocumentId = documentId };
        db.DealRoomEvents.Add(line);
        return line;
    }

    /// <summary>
    /// Checks the counterparties chosen for a room: active ones, or those it names already.
    /// </summary>
    /// <param name="chosen">The chosen counterparties.</param>
    /// <param name="current">The counterparties of the room.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckCounterpartiesAsync(IReadOnlyCollection<Guid> chosen, IReadOnlyCollection<Guid> current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(current);
        var wanted = chosen.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return null;
        }

        var named = current.ToList();
        var found = await db.Counterparties.CountAsync(c => wanted.Contains(c.Id) && (c.IsActive || named.Contains(c.Id)), cancellationToken);
        return found == wanted.Count ? null : Error.Validation(Texts.T("Оберіть контрагентів зі списку."));
    }

    /// <summary>
    /// Whether the user changes a room: a lead who still holds the permission, or a keeper of its unit while nobody leads it.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="place">The user's place in it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    private async Task<bool> MayLeadAsync(DealRoom room, DealRoomMember? place, CancellationToken cancellationToken)
    {
        if (IsGuest || !currentUser.Has(Permissions.Deals.Manage))
        {
            return false;
        }

        if (place is { Role: DealRoomRole.Lead })
        {
            return true;
        }

        return (await GetKeptScopeAsync(cancellationToken)).Contains(room.OrganizationUnitId)
            && !await db.DealRoomMembers.AnyAsync(m => m.RoomId == room.Id && m.LeftAt == null && m.Role == DealRoomRole.Lead, cancellationToken);
    }
}
