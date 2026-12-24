using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Commands.CreateTelegramInvitation;

/// <summary>
/// Makes a one-time code in place of the one before and answers it once. Nothing changes for the account until the bot gets
/// the code, so only that is audited.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="currentUser">The person.</param>
/// <param name="options">The bot.</param>
/// <param name="time">The clock.</param>
internal sealed class CreateTelegramInvitationHandler(MasterDbContext master, ICurrentUser currentUser, IOptions<TelegramOptions> options, TimeProvider time)
    : IRequestHandler<CreateTelegramInvitationCommand, Result<TelegramInvitationDto>>
{
    /// <summary>The server has no bot.</summary>
    public const string UnavailableCode = "telegram_unavailable";

    /// <inheritdoc />
    public async Task<Result<TelegramInvitationDto>> HandleAsync(CreateTelegramInvitationCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!options.Value.IsEnabled)
        {
            return new Error(UnavailableCode, Texts.T("Сповіщення в Telegram на цьому сервері не налаштовано."), ErrorType.Unavailable);
        }

        var stamp = await master.Users.AsNoTracking().Where(u => u.Id == me).Select(static u => u.SecurityStamp).SingleAsync(cancellationToken);
        var fingerprint = JwtTokenService.StampFingerprint(stamp);
        var (code, hash) = TelegramCodes.Create();
        var expires = time.GetUtcNow() + TelegramCodes.Lifetime;
        await master.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO telegram_link_codes (user_id, code_hash, stamp_fingerprint, expires_at) VALUES ({me}, {hash}, {fingerprint}, {expires})
            ON CONFLICT (user_id) DO UPDATE SET code_hash = excluded.code_hash, stamp_fingerprint = excluded.stamp_fingerprint, expires_at = excluded.expires_at
            """,
            cancellationToken);
        return new TelegramInvitationDto($"https://t.me/{options.Value.BotName}?start={code}", expires);
    }
}
