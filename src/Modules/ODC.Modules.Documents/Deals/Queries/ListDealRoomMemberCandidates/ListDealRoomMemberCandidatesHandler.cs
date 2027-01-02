using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomMemberCandidates;

/// <summary>
/// Finds the people, by the rules that letting them in checks (<see cref="DealRoomPeople.CheckAsync"/>).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="external">Finds people of other organizations.</param>
internal sealed class ListDealRoomMemberCandidatesHandler(
    OrganizationDbContext db,
    DealRoomDesk desk,
    Catalog catalog,
    PositionDirectory directory,
    ICurrentUser currentUser,
    ExternalParticipants external)
    : IRequestHandler<ListDealRoomMemberCandidatesQuery, Result<IReadOnlyList<UserLookupItemDto>>>
{
    /// <summary>
    /// The largest number of people offered at once.
    /// </summary>
    private const int MaxCandidates = 10;

    /// <summary>
    /// The fewest characters people are looked for by.
    /// </summary>
    private const int MinTermLength = 2;

    /// <summary>
    /// The most words of the search that are looked for.
    /// </summary>
    private const int MaxWords = 4;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserLookupItemDto>>> HandleAsync(ListDealRoomMemberCandidatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindToLeadAsync(request.RoomId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var words = (request.Term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var term = string.Join(' ', words);
        if (term.Length < MinTermLength)
        {
            return Result<IReadOnlyList<UserLookupItemDto>>.Success([]);
        }

        // Whoever works here and may do what the role asks; as a member also the guests the organization's people let in
        // already. A part of an address finds only the people who work here: a guest's address is not shown, and letters
        // typed one by one would spell it (audit finding OBJ-06).
        var isLead = request.Role == DealRoomRole.Lead;
        var holders = (await db.GetMembersWithAsync(catalog, isLead ? Permissions.Deals.Manage : Permissions.Documents.View, cancellationToken))
            .Where(static u => u.Positions.Any())
            .Select(static u => u.Id);
        var admitted = isLead ? [] : await external.GetAdmittedAsync(cancellationToken);
        var inRoom = db.Set<DealRoomMember>().Where(m => m.RoomId == request.RoomId && m.LeftAt == null).Select(static m => m.UserId);
        var people = db.Members.Where(u => u.IsActive && (holders.Contains(u.Id) || admitted.Contains(u.Id)) && !inRoom.Contains(u.Id));
        foreach (var word in words.Take(MaxWords))
        {
            var address = EmailAddress.SearchTerm(word);
            people = people.Where(u => u.LastName.Contains(word) || u.FirstName.Contains(word) || (u.MiddleName != null && u.MiddleName.Contains(word)) || u.Email == address || (u.Email.Contains(address) && u.Positions.Any()));
        }

        var own = await directory.FindAsync(people.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).ThenBy(static u => u.Id).Take(MaxCandidates), cancellationToken);
        own = await external.DescribeGuestsAsync(own, cancellationToken);

        // A person of another organization who may open documents in theirs is found by the whole e-mail address.
        if (!isLead && own.Count < MaxCandidates)
        {
            var taken = await inRoom.ToListAsync(cancellationToken);
            own.AddRange((await external.SearchAsync(term, Permissions.Documents.View, currentUser.Id, cancellationToken))
                .Where(p => own.All(o => o.Id != p.Id) && !taken.Contains(p.Id)));
        }

        return Result<IReadOnlyList<UserLookupItemDto>>.Success(own);
    }
}
