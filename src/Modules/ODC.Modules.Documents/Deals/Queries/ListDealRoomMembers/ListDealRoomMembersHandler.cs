using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;

/// <summary>
/// Reads the people with their positions, and the organizations of the guests in their place.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="participants">The people of other organizations.</param>
internal sealed class ListDealRoomMembersHandler(OrganizationDbContext db, DealRoomDesk desk, PositionDirectory directory, ExternalParticipants participants)
    : IRequestHandler<ListDealRoomMembersQuery, Result<IReadOnlyList<DealRoomMemberDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DealRoomMemberDto>>> HandleAsync(ListDealRoomMembersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var places = await db.DealRoomMembers.AsNoTracking()
            .Where(m => m.RoomId == request.RoomId && m.LeftAt == null)
            .Select(static m => new
            {
                m.UserId,
                m.Role,
                m.JoinedAt,
                AdmittedBy = new UserRefDto(
                    m.AdmittedById,
                    m.AdmittedBy!.LastName + " " + m.AdmittedBy.FirstName + (m.AdmittedBy.MiddleName != null ? " " + m.AdmittedBy.MiddleName : string.Empty),
                    m.AdmittedBy.PhotoId),
            })
            .ToListAsync(cancellationToken);
        var ids = places.ConvertAll(static p => p.UserId);
        var people = await directory.FindAsync(db.Members.Where(m => ids.Contains(m.Id)), cancellationToken);
        var guests = people.Where(static p => string.IsNullOrEmpty(p.Position)).Select(static p => p.Id).ToHashSet();
        var described = (await participants.DescribeGuestsAsync(people, cancellationToken)).ToDictionary(static p => p.Id);
        return Result<IReadOnlyList<DealRoomMemberDto>>.Success(
        [
            .. places
                .Select(p => (Place: p, Person: described[p.UserId]))
                .OrderByDescending(static p => p.Place.Role == DealRoomRole.Lead)
                .ThenBy(static p => p.Person.FullName, StringComparer.CurrentCulture)
                .Select(p => new DealRoomMemberDto(
                    new UserRefDto(p.Person.Id, p.Person.FullName, p.Person.PhotoId),
                    p.Person.Position,
                    guests.Contains(p.Person.Id),
                    p.Place.Role,
                    p.Place.JoinedAt,
                    p.Place.AdmittedBy)),
        ]);
    }
}
