using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.RemovePushEndpoint;

/// <summary>
/// Forgets the browser with the address, when it is the person's.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="currentUser">The person.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class RemovePushEndpointHandler(MasterDbContext master, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<RemovePushEndpointCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RemovePushEndpointCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var endpoint = request.Removal.Endpoint;
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (await master.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint && s.UserId == me, cancellationToken) is not { } device)
            {
                return Result.Success();
            }

            master.PushSubscriptions.Remove(device);
            audit.Add(AuditActions.PushUnsubscribed, nameof(PushSubscription), device.Id.ToString(), $"Вимкнено сповіщення у браузері: {device.Browser}", AuditTrail.Platform);
            await master.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
