using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Persistence;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Notifications.Queries.GetNotification;

/// <summary>
/// Looks for the notification in every organization of the person.
/// </summary>
/// <param name="across">Reads the person's organizations.</param>
/// <param name="currentUser">The person.</param>
internal sealed class GetNotificationHandler(IAcrossOrganizations across, ICurrentUser currentUser) : IRequestHandler<GetNotificationQuery, Result<NotificationDto>>
{
    /// <inheritdoc />
    public async Task<Result<NotificationDto>> HandleAsync(GetNotificationQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var id = request.Id;
        var parts = await across.ReadEachAsync(
            me,
            async db => await db.Notifications.AsNoTracking().Where(n => n.Id == id && n.UserId == me).Select(NotificationRows.Dto).FirstOrDefaultAsync(cancellationToken),
            cancellationToken);
        foreach (var part in parts)
        {
            if (part.Value is { } found)
            {
                return NotificationRows.In(found, part.Organization);
            }
        }

        return NotificationInbox.NotFound();
    }
}
