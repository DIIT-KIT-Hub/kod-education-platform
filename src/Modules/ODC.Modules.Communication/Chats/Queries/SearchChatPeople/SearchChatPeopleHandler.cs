using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Chats.Queries.SearchChatPeople;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="room">The shared chat rules.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="external">Finds people of other organizations.</param>
internal sealed class SearchChatPeopleHandler(ChatService room, PositionDirectory directory, ExternalParticipants external) : IRequestHandler<SearchChatPeopleQuery, IReadOnlyList<UserLookupItemDto>>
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

        // Every word must match a part of the name or the e-mail ("Іван Петренко" finds "Петренко Іван").
        var people = (await room.GetChatUsersAsync(cancellationToken)).Where(u => u.Id != me);
        foreach (var word in words.Take(4))
        {
            people = people.Where(u => u.LastName.Contains(word) || u.FirstName.Contains(word) || (u.MiddleName != null && u.MiddleName.Contains(word)) || u.Email.Contains(word));
        }

        var own = await external.DescribeGuestsAsync(await directory.FindAsync(people.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).Take(20), cancellationToken), cancellationToken);
        if (own.Count < 20)
        {
            own.AddRange((await external.SearchAsync(term, Permissions.Chats.Use, me, cancellationToken)).Where(p => own.All(o => o.Id != p.Id)));
        }

        return own;
    }
}
