using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;

/// <summary>
/// Saves the settings with their audit entry; settings that change nothing write nothing, and those chosen on a former
/// revision are refused, so two tabs do not write over each other.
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

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            var outcome = await preferences.ChangeAsync(
                me,
                request.Settings.ToPreferences,
                () =>
                {
                    audit.Discard();
                    audit.Add(AuditActions.NotificationSettingsChanged, nameof(User), me.ToString(), "Змінено надсилання сповіщень поза кабінетом", AuditTrail.Platform);
                },
                request.Settings.Revision,
                cancellationToken);
            return outcome == PreferenceChange.Outdated
                ? Error.Conflict(Texts.T("Налаштування сповіщень щойно змінили в іншій вкладці або на іншому пристрої. Перегляньте поточні налаштування й збережіть свій вибір ще раз."), Error.Concurrency().Code)
                : Result.Success();
        });
    }
}
