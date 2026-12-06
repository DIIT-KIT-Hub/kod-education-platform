using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Chats.Queries.SearchChatPeople;

/// <summary>
/// The HTTP side of the slice.
/// </summary>
internal sealed class SearchChatPeopleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        ChatService.MapChats(api).MapGet("people", HandleAsync).RequireRateLimiting(ExternalParticipants.SearchLimit);
    }

    /// <summary>
    /// Finds people to write to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> HandleAsync(IRequestHandler<SearchChatPeopleQuery, IReadOnlyList<UserLookupItemDto>> handler, CancellationToken cancellationToken, string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchChatPeopleQuery(term), cancellationToken));
}
