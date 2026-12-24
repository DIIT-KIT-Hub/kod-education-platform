using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Push.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Queries.GetPushSettings;

/// <summary>
/// Reads the person's browsers. The key of the cabinet is created by the first person who asks.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="keys">The key of the cabinet.</param>
/// <param name="currentUser">The person.</param>
/// <param name="options">The settings.</param>
internal sealed class GetPushSettingsHandler(MasterDbContext master, VapidKeys keys, ICurrentUser currentUser, IOptions<PushOptions> options)
    : IRequestHandler<GetPushSettingsQuery, Result<PushSettingsDto>>
{
    /// <inheritdoc />
    public async Task<Result<PushSettingsDto>> HandleAsync(GetPushSettingsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var devices = await master.PushSubscriptions.AsNoTracking()
            .Where(s => s.UserId == me)
            .OrderBy(static s => s.CreatedAt)
            .Select(static s => new PushDeviceDto(s.Id, s.Browser, s.CreatedAt, s.LastSuccessAt, PushAddress.FingerprintOf(s.Endpoint)))
            .ToListAsync(cancellationToken);
        var key = options.Value.IsEnabled ? await keys.GetAsync(cancellationToken) : null;
        return new PushSettingsDto(key?.PublicKey, devices);
    }
}
