using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// The e-mail that tells the owner a chat was linked to their account: whoever did it with a stolen sign-in is noticed.
/// </summary>
internal static class TelegramEmails
{
    /// <summary>
    /// Builds the e-mail in the owner's language.
    /// </summary>
    /// <param name="user">The owner (with an address).</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail.</returns>
    public static EmailMessage Linked(User user, string siteUrl)
        => EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(
            user.Email!,
            user.EmailConfirmed ? user.FullName : string.Empty,
            EmailPriority.Security,
            new EmailContent(
                Texts.T("Підключено Telegram"),
                Texts.T("Безпека"),
                Texts.T("Підключено Telegram"),
                Texts.T("До Вашого облікового запису підключено чат у Telegram: бот кабінету надсилатиме туди сповіщення без назв документів, номерів та імен."),
                [],
                null,
                Texts.T("Переглянути налаштування"),
                $"{siteUrl.TrimEnd('/')}{NotificationEmailComposer.SettingsPath}",
                Texts.T("Якщо це були не Ви, відключіть Telegram у профілі, змініть пароль і повідомте адміністратора. Якщо новий пристрій не дає цього зробити, попросіть адміністратора завершити всі Ваші сеанси."))));
}
