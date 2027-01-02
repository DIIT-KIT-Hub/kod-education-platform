using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;

/// <summary>
/// <c>DELETE /api/v1/deal-rooms/{id}/members/{userId}</c>.
/// </summary>
internal sealed class RemoveDealRoomMemberEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/members/{userId:guid}", HandleAsync)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Members);

    /// <summary>
    /// Takes a person out of a deal room and its chat (the leads), or leaves it (everybody): they read it no more. 409
    /// <c>deal_room_last_lead</c> for the last lead.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="userId">The person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid userId,
        IRequestHandler<RemoveDealRoomMemberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveDealRoomMemberCommand(id, userId), cancellationToken)).ToNoContent();
}
