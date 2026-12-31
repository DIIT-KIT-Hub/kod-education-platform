using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// The e-mail that tells an administrator a token was created in their name: whoever did it with a stolen sign-in is noticed.
/// It never holds the token.
/// </summary>
internal static class ScimEmails
{
    /// <summary>
    /// Builds the e-mail in the administrator's language.
    /// </summary>
    /// <param name="user">The administrator.</param>
    /// <param name="siteUrl">The cabinet's address.</param>
    /// <param name="name">The connection.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="expiresAt">When the token stops working.</param>
    /// <returns>The e-mail.</returns>
    public static EmailMessage Issued(User user, string siteUrl, string name, string organization, DateTimeOffset expiresAt)
        => EmailLayout.InLanguage(user.Language, () =>
        {
            // An address its owner has not proved is told no name (AccountEmails).
            var known = user.EmailConfirmed;
            var until = TimeZoneInfo.ConvertTime(expiresAt, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);
            List<KeyValuePair<string, string>> details = known
                ? [new(Texts.T("Назва з'єднання"), name), new(Texts.T("Організація"), organization), new(Texts.T("Діє до"), until)]
                : [];
            return EmailLayout.Render(user.Email!, known ? user.FullName : string.Empty, EmailPriority.Security, new EmailContent(
                Texts.T("Створено токен SCIM"),
                Texts.T("Безпека"),
                Texts.T("Створено токен SCIM"),
                Texts.T("Від Вашого імені створено токен, з яким система організації створює, змінює та блокує облікові записи в кабінеті."),
                details,
                null,
                Texts.T("Переглянути з'єднання"),
                $"{siteUrl.TrimEnd('/')}/integrations",
                Texts.T("Якщо це були не Ви, відкличте з'єднання, змініть пароль і повідомте адміністратора. Якщо новий пристрій не дає цього зробити, попросіть адміністратора завершити всі Ваші сеанси.")));
        });
}
