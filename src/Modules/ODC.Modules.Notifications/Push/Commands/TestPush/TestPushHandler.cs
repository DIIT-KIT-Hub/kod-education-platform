using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.TestPush;

/// <summary>
/// Sends the test notification in the language of the request; a browser that is gone is forgotten like at any delivery.
/// </summary>
/// <param name="messages">Sends the messages.</param>
/// <param name="currentUser">The person.</param>
/// <param name="options">The settings.</param>
internal sealed class TestPushHandler(PushMessages messages, ICurrentUser currentUser, IOptions<PushOptions> options) : IRequestHandler<TestPushCommand, Result<PushTestResultDto>>
{
    /// <inheritdoc />
    public async Task<Result<PushTestResultDto>> HandleAsync(TestPushCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!options.Value.IsEnabled)
        {
            return PushErrors.Unavailable();
        }

        var outcomes = await messages.SendAsync(me, PushPayload.Test(Languages.Current), cancellationToken);
        var sent = outcomes.Count(static o => o == PushOutcome.Taken);
        return new PushTestResultDto(sent, outcomes.Count - sent);
    }
}
