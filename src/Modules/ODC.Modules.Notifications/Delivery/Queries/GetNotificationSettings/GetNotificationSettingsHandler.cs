using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;

/// <summary>
/// Reads the settings, the defaults in place of what the person never chose.
/// </summary>
/// <param name="accounts">The accounts with their preferences.</param>
/// <param name="emails">Whether the server sends e-mails.</param>
/// <param name="currentUser">The person.</param>
internal sealed class GetNotificationSettingsHandler(DeliveryRecipients accounts, IEmailOutbox emails, ICurrentUser currentUser)
    : IRequestHandler<GetNotificationSettingsQuery, Result<NotificationSettingsDto>>
{
    /// <inheritdoc />
    public async Task<Result<NotificationSettingsDto>> HandleAsync(GetNotificationSettingsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || !(await accounts.ReadAsync([me], cancellationToken)).TryGetValue(me, out var account))
        {
            return Error.Unauthorized();
        }

        var chosen = account.Preferences;
        return new NotificationSettingsDto(
            chosen.EmailEnabled,
            chosen.DigestHour,
            chosen.EmailModeOf(NotificationCategory.DocumentsAction),
            chosen.EmailModeOf(NotificationCategory.DocumentsProgress),
            chosen.EmailModeOf(NotificationCategory.Chats),
            chosen.EmailModeOf(NotificationCategory.News),
            chosen.EmailModeOf(NotificationCategory.Requests),
            account.EmailConfirmed,
            emails.IsEnabled);
    }
}
