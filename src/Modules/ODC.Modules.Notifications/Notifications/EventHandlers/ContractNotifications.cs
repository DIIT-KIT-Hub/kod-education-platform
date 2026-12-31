using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Reminds the responsible person and the author of a contract of its term, and takes the reminders back once its terms
/// changed or it was closed. Every reminder is a notification of its own, or the later ones, the last day among them, would
/// never leave the cabinet by e-mail (review R9-F01); a second delivery of the same day adds none. Whoever sees a
/// protocol of disagreements nobody settled yet is told of it in the same reminder, by its code.
/// </summary>
/// <param name="facts">Reads the contracts.</param>
/// <param name="notifier">Creates notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ContractNotifications(IContractFacts facts, INotifier notifier, TimeProvider timeProvider) : IDomainEventHandler<ContractReminderDue>, IDomainEventHandler<ContractTermsChanged>
{
    /// <summary>
    /// What follows the day in the code of a reminder that mentions unsettled disagreements.
    /// </summary>
    private const string DisagreementsMark = "+disagreements";

    /// <summary>
    /// The kinds of notifications about the term of a contract.
    /// </summary>
    private static readonly NotificationKind[] Kinds = [NotificationKind.ContractExpiring, NotificationKind.ContractNoticeDeadline, NotificationKind.ContractExpired];

    /// <inheritdoc />
    public async Task HandleAsync(ContractReminderDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var isNotice = domainEvent.Reminder == ContractReminder.NoticeDeadline;
        if (await facts.GetInForceAsync(domainEvent.DocumentId, cancellationToken) is not { } contract || (isNotice ? contract.NoticeOn : contract.EndsOn) != domainEvent.Day)
        {
            // Closed or changed since: there is nothing to remind of.
            return;
        }

        var kind = domainEvent.Reminder switch
        {
            ContractReminder.NoticeDeadline => NotificationKind.ContractNoticeDeadline,
            ContractReminder.Expired => NotificationKind.ContractExpired,
            _ => NotificationKind.ContractExpiring,
        };
        if (kind == NotificationKind.ContractExpired)
        {
            // The one that says the term is over takes the place of those that said it soon would be.
            await notifier.SettleAsync(domainEvent.DocumentId, NotificationKind.ContractExpiring, [], cancellationToken);
        }

        var draft = new NotificationDraft(kind, null, domainEvent.DocumentId, $"{contract.RegistrationNumber} · {contract.Title}", null, $"/documents/{domainEvent.DocumentId}")
        {
            Code = domainEvent.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            OnceSince = KyivTime.StartOfDay(KyivTime.DateOf(timeProvider.GetUtcNow())),
        };
        await notifier.NotifyAsync(draft with { Code = draft.Code + DisagreementsMark }, contract.ToldOfDisagreements, cancellationToken);
        await notifier.NotifyAsync(draft, [.. contract.Keepers.Except(contract.ToldOfDisagreements)], cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(ContractTermsChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        foreach (var kind in Kinds)
        {
            await notifier.SettleAsync(domainEvent.DocumentId, kind, [], cancellationToken);
        }
    }
}
