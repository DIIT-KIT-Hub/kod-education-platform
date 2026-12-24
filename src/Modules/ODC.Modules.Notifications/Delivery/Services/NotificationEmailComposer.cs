using System.Globalization;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Composes the e-mails about notifications in the language of the recipient. They say no more than the row in the cabinet and
/// less: never a quotation of a message, a comment or a file.
/// </summary>
/// <param name="options">The address of the site.</param>
/// <param name="tokens">Makes the unsubscribe links.</param>
internal sealed class NotificationEmailComposer(IOptions<EmailOptions> options, UnsubscribeTokens tokens)
{
    /// <summary>
    /// The page of the settings in the client.
    /// </summary>
    internal const string SettingsPath = "/profile/notifications";

    /// <summary>
    /// The page of the client that stops the e-mails without a sign-in.
    /// </summary>
    internal const string UnsubscribePath = "/unsubscribe";

    /// <summary>
    /// The address the mail programs post to.
    /// </summary>
    internal const string OneClickPath = "/api/v1/notifications/unsubscribe";

    /// <summary>
    /// Gets the address of the site without a slash at its end.
    /// </summary>
    private string Site => options.Value.SiteUrl.TrimEnd('/');

    /// <summary>
    /// Whether an e-mail may be sent to a person at all: an active account whose owner proved the address.
    /// </summary>
    /// <param name="recipient">The person.</param>
    /// <returns>True when it may.</returns>
    public static bool Reaches(DeliveryRecipient recipient) => recipient is { IsActive: true, EmailConfirmed: true, Email.Length: > 0 };

    /// <summary>
    /// Composes the immediate e-mail about a notification.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="recipient">The recipient.</param>
    /// <returns>The e-mail.</returns>
    public EmailMessage Compose(DeliverableNotification notification, DeliveryRecipient recipient)
    {
        var category = NotificationCategories.Of(notification.Kind);
        return EmailLayout.InLanguage(recipient.Language, () =>
        {
            var title = NotificationTitles.Of(notification.Kind, notification.Count);
            var details = new List<KeyValuePair<string, string>>();
            if (!NotificationRecipients.IsAboutThePlatform(notification.Kind))
            {
                details.Add(new(Texts.T("Організація"), notification.Organization.Name));
            }

            details.Add(new(Texts.T("Коли"), MomentOf(notification.CreatedAt)));
            return Render(
                recipient,
                category,
                new EmailContent(
                    LineOf(title, notification.Subject),
                    NotificationTitles.Of(category),
                    title,
                    SingleLine(notification.Subject),
                    details,
                    null,
                    Texts.T("Відкрити в кабінеті"),
                    LinkOf(notification),
                    Texts.T("Ви отримали цей лист, бо в налаштуваннях сповіщень для таких подій увімкнено листи одразу. Лист надіслано автоматично, відповідати на нього не потрібно.")));
        });
    }

    /// <summary>
    /// Composes the digest of a person.
    /// </summary>
    /// <param name="notifications">Their notifications, the newest first.</param>
    /// <param name="recipient">The recipient.</param>
    /// <param name="limit">How many of them are listed; the rest is counted.</param>
    /// <returns>The e-mail.</returns>
    public EmailMessage ComposeDigest(IReadOnlyList<DeliverableNotification> notifications, DeliveryRecipient recipient, int limit)
        => EmailLayout.InLanguage(recipient.Language, () =>
        {
            var sections = notifications
                .Take(limit)
                .GroupBy(static n => (Organization: NotificationRecipients.IsAboutThePlatform(n.Kind) ? null : n.Organization, Category: NotificationCategories.Of(n.Kind)))
                .OrderBy(static g => g.Key.Organization is null)
                .ThenBy(static g => g.Key.Organization?.Name, StringComparer.CurrentCulture)
                .ThenBy(static g => g.Key.Organization?.Id)
                .ThenBy(static g => g.Key.Category)
                .Select(g => new EmailSection(
                    g.Key.Organization is { } organization ? $"{organization.Name} · {NotificationTitles.Of(g.Key.Category)}" : NotificationTitles.Of(g.Key.Category),
                    [.. g.Select(n => new EmailLink(LineOf(NotificationTitles.Of(n.Kind, n.Count), n.Subject), LinkOf(n), MomentOf(n.CreatedAt)))]))
                .ToList();
            var more = notifications.Count - limit;
            return Render(
                recipient,
                null,
                new EmailContent(
                    Texts.T("Непрочитані сповіщення: {0}", notifications.Count),
                    Texts.T("Зведення за день"),
                    Texts.T("Непрочитані сповіщення: {0}", notifications.Count),
                    more > 0 ? Texts.T("Найновіші з них — нижче, ще {0} — у кабінеті.", more) : Texts.T("Ось що чекає на Вас у кабінеті."),
                    [],
                    null,
                    Texts.T("Відкрити кабінет"),
                    Site + "/",
                    Texts.T("Ви отримали цей лист, бо в налаштуваннях сповіщень увімкнено зведення раз на день. Лист надіслано автоматично, відповідати на нього не потрібно."),
                    Sections: sections));
        });

    /// <summary>
    /// Joins what happened with the item.
    /// </summary>
    /// <param name="title">What happened.</param>
    /// <param name="subject">The item.</param>
    /// <returns>One line.</returns>
    private static string LineOf(string title, string subject) => subject.Length == 0 ? title : $"{title}: {SingleLine(subject)}";

    /// <summary>
    /// Puts a title people typed on one line (it goes into the subject of an e-mail).
    /// </summary>
    /// <param name="text">The title.</param>
    /// <returns>The title without control characters.</returns>
    private static string SingleLine(string text) => string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c));

    /// <summary>
    /// Writes a moment in Kyiv time.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The date and the time.</returns>
    private static string MomentOf(DateTimeOffset moment)
        => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);

    /// <summary>
    /// The address of the item: in its organization, or the plain one of the cabinet's own news and requests.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns>The address.</returns>
    private string LinkOf(DeliverableNotification notification)
        => NotificationRecipients.IsAboutThePlatform(notification.Kind)
            ? Site + notification.Link
            : $"{Site}/o/{Uri.EscapeDataString(notification.Organization.Code)}{notification.Link}";

    /// <summary>
    /// Renders an e-mail with the ways to change and to stop such e-mails.
    /// </summary>
    /// <param name="recipient">The recipient.</param>
    /// <param name="category">The category the link stops, or <see langword="null"/> for all of them.</param>
    /// <param name="content">The content.</param>
    /// <returns>The e-mail.</returns>
    private EmailMessage Render(DeliveryRecipient recipient, NotificationCategory? category, EmailContent content)
    {
        var token = tokens.Create(new UnsubscribeTarget(recipient.UserId, category));
        IReadOnlyList<EmailLink> links =
        [
            new EmailLink(Texts.T("Змінити налаштування сповіщень"), Site + SettingsPath),
            new EmailLink(category is null ? Texts.T("Більше не надсилати листів про сповіщення") : Texts.T("Більше не надсилати таких листів"), $"{Site}{UnsubscribePath}#token={token}"),
        ];
        return EmailLayout.Render(recipient.Email!, recipient.Name, EmailPriority.Notice, content with { FooterLinks = links })
            with { UnsubscribeUrl = $"{Site}{OneClickPath}?token={token}" };
    }
}
