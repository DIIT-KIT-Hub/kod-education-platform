using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;

/// <summary>
/// <c>PUT /api/v1/notifications/read</c>.
/// </summary>
internal sealed class MarkAllNotificationsReadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("read", HandleAsync)
            .WorksWhileReadOnly("a mark of what the person has read");

    /// <summary>
    /// Marks every notification read.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IRequestHandler<MarkAllNotificationsReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkAllNotificationsReadCommand(), cancellationToken)).ToNoContent();
}
