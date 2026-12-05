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
/// Deletes the read notifications of the current user, in all their organizations.
/// </summary>
public static class DeleteReadNotifications
{
    /// <summary>
    /// The request.
    /// </summary>
    [NoPermission("The person's own data: the handler reads only theirs.")]
    public sealed record Command : ICommand<Result>;

    /// <summary>
    /// Deletes them.
    /// </summary>
    /// <param name="inbox">The user's notifications.</param>
    internal sealed class Handler(NotificationInbox inbox) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            await inbox.ChangeEverywhereAsync(
                async (db, me) =>
                {
                    var read = await db.Notifications.Where(n => n.UserId == me && n.ReadAt != null).ToListAsync(cancellationToken);
                    if (read.Count > 0)
                    {
                        db.Notifications.RemoveRange(read);
                        await db.SaveChangesAsync(cancellationToken);
                    }
                },
                cancellationToken);
            return Result.Success();
        }
    }

    /// <summary>
    /// <c>DELETE /api/v1/notifications/read</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapNotifications().MapDelete("read", HandleAsync);

        /// <summary>
        /// Deletes the read notifications.
        /// </summary>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(IRequestHandler<Command, Result> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(), cancellationToken)).ToNoContent();
    }
}
