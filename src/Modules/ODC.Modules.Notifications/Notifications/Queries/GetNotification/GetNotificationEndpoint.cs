using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Queries.GetNotification;

/// <summary>
/// <c>GET /api/v1/notifications/{id}</c>.
/// </summary>
internal sealed class GetNotificationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// One notification of the person, wherever it is kept: a message outside the cabinet names only its identifier.
    /// </summary>
    /// <param name="id">The notification.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The notification; 404 for another person's or a deleted one.</returns>
    private static async Task<Results<Ok<NotificationDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetNotificationQuery, Result<NotificationDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNotificationQuery(id), cancellationToken)).ToOk();
}
