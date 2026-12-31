using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The e-mail that tells the owner a key was created in their name: whoever did it with a stolen sign-in is noticed. It never
/// holds the key.
/// </summary>
internal static class ApiKeyEmails
{
    /// <summary>
    /// Builds the e-mail in the owner's language.
    /// </summary>
    /// <param name="user">The owner (with an address).</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <param name="name">The name of the key.</param>
    /// <param name="organization">The organization it works in.</param>
    /// <param name="expiresAt">The end of the key.</param>
    /// <returns>The e-mail.</returns>
    public static EmailMessage Created(User user, string siteUrl, string name, string organization, DateTimeOffset expiresAt)
        => EmailLayout.InLanguage(user.Language, () =>
        {
            // An address its owner has not proved is told no name (AccountEmails).
            var known = user.EmailConfirmed;
            List<KeyValuePair<string, string>> details = known
                ? [new(Texts.T("Назва ключа API"), name), new(Texts.T("Організація"), organization), new(Texts.T("Діє до"), TimeZoneInfo.ConvertTime(expiresAt, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", System.Globalization.CultureInfo.CurrentCulture))]
                : [];
            return EmailLayout.Render(user.Email!, known ? user.FullName : string.Empty, EmailPriority.Security, new EmailContent(
                Texts.T("Створено ключ API"),
                Texts.T("Безпека"),
                Texts.T("Створено ключ API"),
                Texts.T("У Вашому обліковому записі створено ключ API: з ним інша програма працює з кабінетом від Вашого імені."),
                details,
                null,
                Texts.T("Переглянути ключі"),
                $"{siteUrl.TrimEnd('/')}/integrations",
                Texts.T("Якщо це були не Ви, відкличте ключ, змініть пароль і повідомте адміністратора. Якщо новий пристрій не дає цього зробити, попросіть адміністратора завершити всі Ваші сеанси.")));
        });
}
