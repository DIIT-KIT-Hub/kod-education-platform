using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Chats.Queries.SearchChatPeople;

/// <summary>
/// Handles the request. A person who works in the organization finds its people who use chats by any part of the name
/// or e-mail; a guest (someone of another organization, or who left this one) never lists its staff: they find only the
/// people they already share a chat with, or one person by the whole e-mail address (review R2-T03).
/// </summary>
/// <param name="room">The shared chat rules.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="external">Finds people of other organizations.</param>
/// <param name="organization">Why the user acts in the organization (a guest finds less).</param>
/// <param name="db">The organization's database (the chats a guest shares).</param>
internal sealed class SearchChatPeopleHandler(ChatService room, PositionDirectory directory, ExternalParticipants external, OrganizationContext organization, OrganizationDbContext db)
    : IRequestHandler<SearchChatPeopleQuery, IReadOnlyList<UserLookupItemDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserLookupItemDto>> HandleAsync(SearchChatPeopleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var term = request.Term;
        var words = (term ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (room.Me is not { } me || words.Length == 0 || string.Join(' ', words).Length < 2)
        {
            return [];
        }

        var people = (await room.GetChatUsersAsync(cancellationToken)).Where(u => u.Id != me);
        if (organization.Access == OrganizationAccess.Guest)
        {
            var email = EmailAddress.Normalize(term?.Trim());
            var chats = db.Set<ChatMember>();
            people = people.Where(u =>
                chats.Any(other => other.UserId == u.Id && chats.Any(mine => mine.ChatId == other.ChatId && mine.UserId == me))
                || (email != null && u.Email == email));
        }

        // Every word must match a part of the name or the e-mail ("Іван Петренко" finds "Петренко Іван").
        // A whole address is looked for as the accounts keep it (its domain in ASCII, review R1-Z04); a part of one finds
        // only the people who work here, or letters typed one by one would spell a guest's address (audit finding OBJ-06).
        foreach (var word in words.Take(4))
        {
            var address = EmailAddress.SearchTerm(word);
            people = people.Where(u => u.LastName.Contains(word) || u.FirstName.Contains(word) || (u.MiddleName != null && u.MiddleName.Contains(word)) || u.Email == address || (u.Email.Contains(address) && u.Positions.Any()));
        }

        var own = await external.DescribeGuestsAsync(await directory.FindAsync(people.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).Take(20), cancellationToken), cancellationToken);
        if (own.Count < 20)
        {
            own.AddRange((await external.SearchAsync(term, Permissions.Chats.Use, me, cancellationToken)).Where(p => own.All(o => o.Id != p.Id)));
        }

        return own;
    }
}
