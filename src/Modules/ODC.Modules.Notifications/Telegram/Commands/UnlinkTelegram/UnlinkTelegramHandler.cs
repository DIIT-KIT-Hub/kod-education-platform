using ODC.Modules.Notifications.Telegram.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Commands.UnlinkTelegram;

/// <summary>
/// Takes the link of the person's chat back.
/// </summary>
/// <param name="links">The links.</param>
/// <param name="currentUser">The person.</param>
internal sealed class UnlinkTelegramHandler(TelegramLinks links, ICurrentUser currentUser) : IRequestHandler<UnlinkTelegramCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UnlinkTelegramCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        _ = await links.UnlinkAsync(me, "у профілі", cancellationToken);
        return Result.Success();
    }
}
