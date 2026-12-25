using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// The letter that invites a person without an account. It never tells what the document is called or about: whoever reads
/// the mailbox learns only that somebody of an organization asks for a signature.
/// </summary>
internal static class ExternalLetters
{
    /// <summary>
    /// The page of the client where the code is entered.
    /// </summary>
    public const string PagePath = "/sign";

    /// <summary>
    /// Writes the letter, in Ukrainian: the language of a person without an account is not known.
    /// </summary>
    /// <param name="signer">The person.</param>
    /// <param name="code">The code.</param>
    /// <param name="organization">The name of the organization.</param>
    /// <param name="sender">The name of the author.</param>
    /// <param name="number">The registration number of the document, if it has one yet.</param>
    /// <param name="expiresAt">When the invitation ends.</param>
    /// <param name="siteUrl">The address of the cabinet.</param>
    /// <returns>The letter.</returns>
    public static EmailMessage Invitation(InvitedSigner signer, InvitationCode code, string organization, string sender, string? number, DateTimeOffset expiresAt, string siteUrl)
        => EmailLayout.InLanguage(null, () =>
        {
            var page = siteUrl.TrimEnd('/') + PagePath;
            var end = TimeZoneInfo.ConvertTime(expiresAt, KyivTime.Zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture);

            // The code stands after «#», so that no server, proxy or log on the way ever gets it.
            return EmailLayout.Render(signer.Email, signer.Name, EmailPriority.Invitation, new EmailContent(
                number is null ? Texts.T("Запрошення підписати документ") : Texts.T("Запрошення підписати документ {0}", number),
                Texts.T("Запрошення підписати"),
                Texts.T("Вас просять підписати документ"),
                Texts.T("Не переходьте за посиланнями з листів: відкрийте {0} у браузері самі та введіть код. Спершу кабінет перевірить Ваш ключ електронного підпису і лише потім покаже документ.", page),
                [
                    KeyValuePair.Create(Texts.T("Організація"), organization),
                    KeyValuePair.Create(Texts.T("Надіслав документ"), sender),
                    .. number is null ? Array.Empty<KeyValuePair<string, string>>() : [KeyValuePair.Create(Texts.T("Номер документа"), number)],
                    KeyValuePair.Create(Texts.T("Запрошення діє до"), end),
                ],
                null,
                Texts.T("Відкрити сторінку підписання"),
                $"{page}#{code}",
                Texts.T("Кабінет ніколи не просить надіслати пароль або файл ключа листом. Якщо Ви не чекали цього запрошення, просто не відповідайте на нього."),
                code.ToString()));
        });
}
