using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.CreateDealRoom;

/// <summary>
/// Creates the room, its first member and its chat in one transaction.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="organization">The organization, whose root unit has its identifier.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="chats">The chats of the rooms.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateDealRoomHandler(
    OrganizationDbContext db,
    OrganizationContext organization,
    ICurrentUser currentUser,
    DealRoomDesk desk,
    IRoomChats chats,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<CreateDealRoomCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateDealRoomCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (await FindUnitAsync(request.OrganizationUnitId, me, cancellationToken) is not { } unitId)
        {
            return Error.Validation(Texts.T("Оберіть підрозділ, у якому Ви можете вести угоди."));
        }

        var chatId = Guid.Empty;
        var result = await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await CountLimits.LockAsync(db, DealRoomDesk.RoomsLock, null, ct);
                if (await db.DealRooms.CountAsync(static r => r.State == DealRoomState.Open, ct) >= DealRoom.MaxOpen)
                {
                    return DealRoomDesk.TooManyRooms();
                }

                if (await desk.CheckCounterpartiesAsync(request.CounterpartyIds, [], ct) is { } refusal)
                {
                    return refusal;
                }

                var room = new DealRoom(request.Name, request.Description, unitId, me);
                room.SetCounterparties(request.CounterpartyIds);
                chatId = chats.Create(room.Id, me, room.Name);
                room.TalkIn(chatId);
                db.DealRooms.Add(room);
                db.DealRoomMembers.Add(new DealRoomMember(room.Id, me, DealRoomRole.Lead, me, timeProvider.GetUtcNow()));
                desk.Record(room.Id, DealRoomEventKind.Created, me);
                audit.Add(AuditActions.DealRoomCreated, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»");
                await db.SaveChangesAsync(ct);
                return room.Id;
            },
            async (created, ct) => created.IsSuccess && await db.DealRooms.AnyAsync(r => r.Id == created.Value, ct),
            cancellationToken));
        if (result.IsSuccess)
        {
            await chats.AnnounceAsync(chatId, [me], [], cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// The unit of the new room: the chosen one, else that of the user's position, else the organization itself.
    /// </summary>
    /// <param name="chosen">The chosen unit.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit, or <see langword="null"/> when the user keeps no deals there.</returns>
    private async Task<Guid?> FindUnitAsync(Guid? chosen, Guid userId, CancellationToken cancellationToken)
    {
        var scope = await desk.GetKeptScopeAsync(cancellationToken);
        if (chosen is { } unit)
        {
            return scope.Contains(unit) && await db.OrganizationUnits.AnyAsync(u => u.Id == unit && u.IsActive, cancellationToken) ? unit : null;
        }

        var own = await db.StaffPositions.AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderByDescending(static p => p.IsPrimary)
            .Select(static p => p.OrganizationUnitId)
            .ToListAsync(cancellationToken);
        var root = organization.Require().Id;
        return own.Append(root).Where(scope.Contains).Select(static id => (Guid?)id).FirstOrDefault();
    }
}
