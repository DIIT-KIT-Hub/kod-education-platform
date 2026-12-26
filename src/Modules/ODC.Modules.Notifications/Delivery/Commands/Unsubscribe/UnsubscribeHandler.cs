using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;

/// <summary>
/// Stops the e-mails a link names. A link used again, or of an account that is gone, answers alike.
/// </summary>
/// <param name="tokens">Reads the token.</param>
/// <param name="preferences">The preferences.</param>
/// <param name="master">The master database.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class UnsubscribeHandler(UnsubscribeTokens tokens, DeliveryPreferenceStore preferences, MasterDbContext master, IAuditLogger audit)
    : IRequestHandler<UnsubscribeCommand, Result<UnsubscribedDto>>
{
    /// <summary>
    /// The code of a link that does not work.
    /// </summary>
    internal const string InvalidCode = "unsubscribe_invalid";

    /// <inheritdoc />
    public async Task<Result<UnsubscribedDto>> HandleAsync(UnsubscribeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (tokens.Read(request.Token) is not { } target)
        {
            return Error.Validation(Texts.T("Посилання не дійсне або його строк минув. Змініть налаштування сповіщень у профілі кабінету."), InvalidCode);
        }

        if (await master.Users.AnyAsync(u => u.Id == target.UserId, cancellationToken))
        {
            await preferences.ChangeAsync(
                target.UserId,
                current => Stop(current, target.Category),
                () =>
                {
                    // Nobody is signed in: the entry names the account the link was made for, and no author.
                    audit.Discard();
                    audit.Add(AuditActions.NotificationsUnsubscribed, nameof(User), target.UserId.ToString(), DetailsOf(target.Category), AuditTrail.Platform);
                },
                shownRevision: null,
                cancellationToken);
        }

        return new UnsubscribedDto(target.Category);
    }

    /// <summary>
    /// The preferences without what the link stops.
    /// </summary>
    /// <param name="current">The current preferences.</param>
    /// <param name="category">The category, or <see langword="null"/> for all.</param>
    /// <returns>The new preferences.</returns>
    private static DeliveryPreferences Stop(DeliveryPreferences current, NotificationCategory? category)
        => category is { } one
            ? current with { Email = new Dictionary<NotificationCategory, DeliveryMode>(current.Email) { [one] = DeliveryMode.Off } }
            : current with { EmailEnabled = false };

    /// <summary>
    /// Describes the change for the audit trail, whose texts are Ukrainian.
    /// </summary>
    /// <param name="category">The category, or <see langword="null"/> for all.</param>
    /// <returns>The details.</returns>
    private static string DetailsOf(NotificationCategory? category)
        => category is { } one
            ? $"За посиланням з листа вимкнено листи про сповіщення «{EmailLayout.InLanguage(Languages.Ukrainian, () => NotificationTitles.Of(one))}»"
            : "За посиланням з листа вимкнено всі листи про сповіщення";
}
