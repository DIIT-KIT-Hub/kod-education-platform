using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Queries.GetTelegramSettings;

/// <summary>
/// Reads the person's link.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="currentUser">The person.</param>
/// <param name="options">The bot.</param>
internal sealed class GetTelegramSettingsHandler(MasterDbContext master, ICurrentUser currentUser, IOptions<TelegramOptions> options)
    : IRequestHandler<GetTelegramSettingsQuery, Result<TelegramSettingsDto>>
{
    /// <inheritdoc />
    public async Task<Result<TelegramSettingsDto>> HandleAsync(GetTelegramSettingsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var linked = await master.TelegramLinks.AsNoTracking().Where(l => l.UserId == me).Select(static l => (DateTimeOffset?)l.LinkedAt).FirstOrDefaultAsync(cancellationToken);
        var bot = options.Value;
        return new TelegramSettingsDto(bot.IsEnabled, bot.IsEnabled ? bot.BotName : null, linked);
    }
}
