using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Email;

/// <summary>
/// The notices of what happened to the owner's own ways in (audit AUTH-03, OWASP ASVS 5.0 §6.3.7): a changed password, a new
/// authenticator, new or used recovery codes, a right password with a wrong code; and the code that lets an authenticator be
/// connected after a reset (audit AUTH-02). Whoever does these things with a stolen session or password does not have the
/// mailbox, so the owner learns of them. Each is queued in the very save it tells of. Like <see cref="AccountEmails"/>, an
/// e-mail to an address nobody proved names nobody.
/// </summary>
public static class AccountSecurityEmails
{
    /// <summary>
    /// The path of the security settings in the client application.
    /// </summary>
    public const string SecurityPath = "/profile/security";

    /// <summary>
    /// Gets the advice that ends the notice of a change only the owner should make.
    /// </summary>
    private static string NotYou => Texts.T("Якщо це зробили не Ви, негайно зверніться до адміністратора: хтось користується Вашим обліковим записом.");

    /// <summary>
    /// Builds the notice that the owner's password was changed in the profile.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage PasswordChanged(User user, string siteUrl)
        => Notice(user, siteUrl, static () => new NoticeText(
            Texts.T("Пароль до КОД змінено"),
            Texts.T("Пароль змінено"),
            Texts.T("У профілі Вашого облікового запису змінено пароль. Входи на інших пристроях завершено."),
            NotYou));

    /// <summary>
    /// Builds the notice that an authenticator was connected to the account: a new one in place of the former in the profile,
    /// or the first one after an administrator's reset.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="replaced">Whether it took the place of the former one.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage AuthenticatorConnected(User user, bool replaced, string siteUrl)
        => Notice(user, siteUrl, () => new NoticeText(
            Texts.T("До облікового запису КОД підключено новий автентифікатор"),
            Texts.T("Підключено новий автентифікатор"),
            replaced
                ? Texts.T("У профілі Вашого облікового запису замінено застосунок-автентифікатор. Коди попереднього більше не діють, видано нові резервні коди, а сеанси на інших пристроях завершено.")
                : Texts.T("Під час входу до Вашого облікового запису підключено застосунок-автентифікатор і видано нові резервні коди."),
            NotYou));

    /// <summary>
    /// Builds the notice that the account was linked with a provider: whoever signs in there is let in without the password.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="provider">The provider's name.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage SignInLinked(User user, string provider, string siteUrl)
        => Notice(
            user,
            siteUrl,
            static () => new NoticeText(
                Texts.T("До облікового запису КОД під'єднано вхід через провайдера"),
                Texts.T("Під'єднано вхід через провайдера"),
                Texts.T("Тепер до Вашого облікового запису можна входити через провайдера організації замість пароля. Код автентифікатора потрібен, як і раніше."),
                NotYou),
            () => [new(Texts.T("Провайдер"), provider)]);

    /// <summary>
    /// Builds the notice that a new set of recovery codes was made.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage RecoveryCodesReplaced(User user, string siteUrl)
        => Notice(user, siteUrl, static () => new NoticeText(
            Texts.T("Резервні коди КОД створено наново"),
            Texts.T("Створено нові резервні коди"),
            Texts.T("У профілі Вашого облікового запису створено нові резервні коди. Попередні більше не діють."),
            NotYou));

    /// <summary>
    /// Builds the notice that a recovery code was used instead of the authenticator.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="left">The codes left.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage RecoveryCodeUsed(User user, int left, string siteUrl)
        => Notice(
            user,
            siteUrl,
            static () => new NoticeText(
                Texts.T("Використано резервний код КОД"),
                Texts.T("Використано резервний код"),
                Texts.T("Замість коду автентифікатора для Вашого облікового запису введено одноразовий резервний код. Якщо телефон втрачено, замініть автентифікатор у розділі безпеки профілю."),
                NotYou),
            () => [new(Texts.T("Залишилося резервних кодів"), left.ToString(CultureInfo.CurrentCulture))]);

    /// <summary>
    /// Builds the notice that somebody entered the right password in a browser the account never signed in from, but a wrong
    /// code: they may know the password. At most one a day.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage SecondFactorFailed(User user, string siteUrl)
        => Notice(user, siteUrl, static () => new NoticeText(
            Texts.T("Невдала спроба входу до КОД із Вашим паролем"),
            Texts.T("Хтось увів Ваш пароль"),
            Texts.T("У браузері, з якого Ви ще не входили до кабінету, введено правильний пароль Вашого облікового запису, але неправильний код. Увійти не вдалося."),
            Texts.T("Якщо це були Ви, нічого робити не треба. Якщо ні, хтось знає Ваш пароль: негайно змініть його в розділі безпеки профілю.")));

    /// <summary>
    /// Builds the e-mail with the code that lets an authenticator be connected after an administrator's reset (audit
    /// AUTH-02): the password alone is not enough then.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="code">The code.</param>
    /// <param name="lifetime">How long the code is valid.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage AuthenticatorSetupCode(User user, string code, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(user);
        var minutes = ((int)Math.Ceiling(lifetime.TotalMinutes)).ToString(CultureInfo.InvariantCulture);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, AccountEmails.NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Код для підключення автентифікатора КОД"),
            Texts.T("Код підтвердження"),
            Texts.T("Підтвердьте, що це Ви"),
            Texts.T("Адміністратор скинув автентифікатор Вашого облікового запису. Щоб підключити новий, введіть цей код на сторінці входу, де його запитано. Код діє {0} хв.", minutes),
            [],
            null,
            null,
            null,
            Texts.T("Нікому не повідомляйте цей код: працівники КОД ніколи його не запитують. Якщо Ви зараз не входите до кабінету, хтось знає Ваш пароль: негайно зверніться до адміністратора."),
            code)));
    }

    /// <summary>
    /// Builds a notice with a button that opens the security settings.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <param name="text">Makes the texts (called in the user's language).</param>
    /// <param name="details">Makes the lines below the login, if any (called in the user's language).</param>
    /// <returns>The e-mail.</returns>
    private static EmailMessage Notice(User user, string siteUrl, Func<NoticeText> text, Func<IReadOnlyList<KeyValuePair<string, string>>>? details = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(siteUrl);
        return EmailLayout.InLanguage(user.Language, () =>
        {
            var (subject, heading, body, advice) = text();
            return EmailLayout.Render(user.Email!, AccountEmails.NameFor(user), EmailPriority.Security, new EmailContent(
                subject,
                Texts.T("Безпека"),
                heading,
                body,
                [new(Texts.T("Логін"), user.Email!), .. details?.Invoke() ?? []],
                null,
                Texts.T("Відкрити налаштування безпеки"),
                siteUrl.TrimEnd('/') + SecurityPath,
                advice));
        });
    }

    /// <summary>
    /// The texts of a notice.
    /// </summary>
    /// <param name="Subject">The subject.</param>
    /// <param name="Heading">The heading.</param>
    /// <param name="Body">What happened.</param>
    /// <param name="Advice">What to do when it was not the owner.</param>
    private sealed record NoticeText(string Subject, string Heading, string Body, string Advice);
}
