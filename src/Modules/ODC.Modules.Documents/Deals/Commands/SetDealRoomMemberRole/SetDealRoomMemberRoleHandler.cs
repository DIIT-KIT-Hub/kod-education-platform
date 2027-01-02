using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;

/// <summary>
/// Changes the role unless the room would stay without a lead.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="people">The people of the rooms.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SetDealRoomMemberRoleHandler(OrganizationDbContext db, DealRoomDesk desk, DealRoomPeople people, IAuditLogger audit)
    : IRequestHandler<SetDealRoomMemberRoleCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(SetDealRoomMemberRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ChangeAsync(
            DealRoomDesk.MembersLock,
            request.RoomId,
            async ct =>
            {
                var found = await desk.FindToLeadAsync(request.RoomId, ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var room = found.Value.Room;
                var member = await db.DealRoomMembers.FirstOrDefaultAsync(m => m.RoomId == room.Id && m.UserId == request.UserId && m.LeftAt == null, ct);
                if (member is null)
                {
                    return DealRoomPeople.NotFound();
                }

                if (member.Role == request.Role)
                {
                    return Result.Success();
                }

                if (request.Role == DealRoomRole.Lead)
                {
                    if (await people.CheckAsync([member.UserId], request.Role, ct) is { } refusal)
                    {
                        return refusal;
                    }
                }
                else if (await people.IsLastLeadAsync(room.Id, member.UserId, ct))
                {
                    return DealRoomPeople.LastLead();
                }

                member.Take(request.Role);
                audit.Add(AuditActions.DealRoomUpdated, nameof(DealRoom), room.Id.ToString(), $"«{room.Name}»: {request.Role}");
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken);
    }
}
