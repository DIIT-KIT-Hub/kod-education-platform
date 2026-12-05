using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications;

/// <summary>
/// Marks every notification of the current user read, in all their organizations.
/// </summary>
public static class MarkAllNotificationsRead
{
    /// <summary>
    /// The request.
    /// </summary>
    [NoPermission("The person's own data: the handler reads only theirs.")]
    public sealed record Command : ICommand<Result>;

    /// <summary>
    /// Marks them.
    /// </summary>
    /// <param name="inbox">The user's notifications.</param>
    /// <param name="timeProvider">The clock.</param>
    internal sealed class Handler(NotificationInbox inbox, TimeProvider timeProvider)
        : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            var moment = timeProvider.GetUtcNow();
            await inbox.ChangeEverywhereAsync(
                async (db, me) =>
                {
                    var unread = await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null).ToListAsync(cancellationToken);
                    if (unread.Count > 0)
                    {
                        unread.ForEach(n => n.MarkRead(moment));
                        await db.SaveChangesAsync(cancellationToken);
                    }
                },
                cancellationToken);
            return Result.Success();
        }
    }

    /// <summary>
    /// <c>PUT /api/v1/notifications/read</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapPut("read", HandleAsync);

        /// <summary>
        /// Marks every notification read.
        /// </summary>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(IRequestHandler<Command, Result> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(), cancellationToken)).ToNoContent();
    }
}
