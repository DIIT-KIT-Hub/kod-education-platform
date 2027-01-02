using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomState;

/// <summary>
/// <c>PUT /api/v1/deal-rooms/{id}/state</c>.
/// </summary>
internal sealed class SetDealRoomStateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/state", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Rooms);

    /// <summary>
    /// Closes a deal room (its members go on reading it), opens it again or puts it into the archive (only people of the
    /// organization read it then). 409 <c>concurrency</c> for another revision.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="body">The state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        DealRoomStateRequestDto body,
        IRequestHandler<SetDealRoomStateCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetDealRoomStateCommand(id, body.State!.Value, body.Revision), cancellationToken)).ToNoContent();
}
