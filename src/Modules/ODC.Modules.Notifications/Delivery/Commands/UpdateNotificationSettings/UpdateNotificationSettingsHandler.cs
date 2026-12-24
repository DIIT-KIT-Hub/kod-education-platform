using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;

/// <summary>
/// Saves the settings with their audit entry; settings that change nothing write nothing.
/// </summary>
/// <param name="preferences">The preferences.</param>
/// <param name="currentUser">The person.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class UpdateNotificationSettingsHandler(DeliveryPreferenceStore preferences, ICurrentUser currentUser, IAuditLogger audit)
    : IRequestHandler<UpdateNotificationSettingsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateNotificationSettingsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var wanted = request.Settings.ToPreferences();
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            await preferences.ChangeAsync(
                me,
                _ => wanted,
                () =>
                {
                    audit.Discard();
                    audit.Add(AuditActions.NotificationSettingsChanged, nameof(User), me.ToString(), "Змінено надсилання сповіщень поза кабінетом", AuditTrail.Platform);
                },
                cancellationToken);
            return Result.Success();
        });
    }
}
