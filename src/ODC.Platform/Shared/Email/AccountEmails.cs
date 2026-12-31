using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Email;

/// <summary>
/// E-mails about the account itself: the invitation of a new account, the notices of a password reset and of an
/// authenticator reset, the one-time
/// activation code, the code that confirms a changed address, the notice of a changed address, the notice of a lock
/// after wrong codes and the notice of a taxpayer number another account confirmed. None of them carries a password; the owner chooses one on the activation page.
/// The notices of what the owner's own ways in went through are <see cref="AccountSecurityEmails"/>.
/// </summary>
/// <remarks>
/// An address nobody proved yet (<c>EmailConfirmed</c> false: a new account, an address changed in the profile or by an
/// administrator) may be a mistyped one of a stranger, so an e-mail to it names nobody (review R1-X01): no name in the
/// greeting or the recipient's header (<see cref="NameFor"/>). The activation and the confirmation in the profile prove
/// it.
/// </remarks>
public static class AccountEmails
{
    /// <summary>
    /// The path of the activation page in the client application.
    /// </summary>
    public const string ActivationPath = "/account/activate";

    /// <summary>
    /// The path of the profile page in the client application (where a new address is confirmed).
    /// </summary>
    public const string ProfilePath = "/profile";

    /// <summary>
    /// Builds the invitation to activate a new account.
    /// </summary>
    /// <param name="user">The new user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage Invitation(User user, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Invitation, new EmailContent(
            Texts.T("Ваш обліковий запис у КОД створено"),
            Texts.T("Запрошення"),
            user.EmailConfirmed ? Texts.T("Вітаємо, {0}!", user.FirstName) : Texts.T("Вітаємо!"),
            Texts.T("Для Вас створено обліковий запис у Кабінеті організаційних документів. Активуйте його: підтвердьте пошту одноразовим кодом, придумайте пароль, підключіть автентифікатор і додайте фото."),
            [new(Texts.T("Логін"), user.Email!)],
            null,
            Texts.T("Активувати обліковий запис"),
            ActivationUrl(siteUrl),
            Texts.T("Ви отримали цей лист, бо адміністратор створив для Вас обліковий запис у КОД. Пароль Ви придумаєте самі: ніхто, крім Вас, його не знатиме й не надсилатиме. Якщо Ви не очікували цього листа, просто проігноруйте його."))));
    }

    /// <summary>
    /// Builds the notice that an administrator reset the password. A blocked account is told without the call to activate
    /// it (review R1-X02): its activation sends no code while it is blocked, so the button would lead nowhere. It gets the
    /// notice with the call once it is unblocked (review R1-A01).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage PasswordReset(User user, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.IsActive)
        {
            return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
                Texts.T("Пароль до КОД скинуто"),
                Texts.T("Безпека"),
                Texts.T("Пароль скинуто"),
                Texts.T("Адміністратор скинув пароль Вашого облікового запису. Обліковий запис зараз заблоковано, увійти не можна."),
                [new(Texts.T("Логін"), user.Email!)],
                null,
                null,
                null,
                Texts.T("Якщо Ви цього не очікували, зверніться до адміністратора."))));
        }

        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Пароль до КОД скинуто"),
            Texts.T("Безпека"),
            Texts.T("Задайте новий пароль"),
            Texts.T("Адміністратор скинув пароль Вашого облікового запису, усі сеанси завершено, а ключі доступу, якщо Ви їх додавали, видалено. Щоб знову увійти, пройдіть активацію: підтвердьте пошту одноразовим кодом і придумайте новий пароль."),
            [new(Texts.T("Логін"), user.Email!)],
            null,
            Texts.T("Задати новий пароль"),
            ActivationUrl(siteUrl),
            Texts.T("Якщо Ви не просили скинути пароль, зверніться до адміністратора."))));
    }

    /// <summary>
    /// Builds the notice that an administrator reset the authenticator (review R1-X02): whoever signs in next with the
    /// password connects an authenticator of their own, so the owner must hear of it. A blocked account is told that it is
    /// blocked instead of being asked to sign in.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage AuthenticatorReset(User user, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Автентифікатор КОД скинуто"),
            Texts.T("Безпека"),
            Texts.T("Автентифікатор скинуто"),
            user.IsActive
                ? Texts.T("Адміністратор скинув автентифікатор Вашого облікового запису, усі сеанси завершено, а ключі доступу, якщо Ви їх додавали, видалено. Під час наступного входу підключіть автентифікатор знову: крім пароля, знадобиться код, який надійде на цю адресу.")
                : Texts.T("Адміністратор скинув автентифікатор Вашого облікового запису. Обліковий запис зараз заблоковано, увійти не можна."),
            [new(Texts.T("Логін"), user.Email!)],
            null,
            user.IsActive ? Texts.T("Відкрити кабінет") : null,
            user.IsActive ? siteUrl.TrimEnd('/') + "/" : null,
            Texts.T("Якщо Ви цього не очікували, негайно зверніться до адміністратора."))));
    }

    /// <summary>
    /// Builds the notice that a refresh token of a sign-in was used from two places: its cookies may have been copied to
    /// somebody else's browser.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="ended">Whether the cabinet ended the sign-in; otherwise it goes on and the owner decides.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage SignInCopied(User user, bool ended, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Підозріле використання Вашого сеансу в КОД"),
            Texts.T("Безпека"),
            Texts.T("Сеанс використано з двох місць"),
            ended
                ? Texts.T("Дані одного з Ваших сеансів у кабінеті надійшли повторно з іншого браузера або мережі. Можливо, їх скопійовано, тому кабінет завершив цей сеанс. Увійдіть знову.")
                : Texts.T("Дані одного з Ваших сеансів у кабінеті надійшли з різних браузерів або мереж. Так буває, коли Ви переходите з однієї мережі в іншу, але можливо, що дані сеансу скопійовано."),
            [new(Texts.T("Логін"), user.Email!)],
            null,
            Texts.T("Відкрити кабінет"),
            siteUrl.TrimEnd('/') + ProfilePath,
            Texts.T("Якщо це були не Ви, завершіть усі інші сеанси в розділі безпеки профілю, змініть пароль і повідомте адміністратора. Якщо новий пристрій не дає цього зробити, попросіть адміністратора завершити всі Ваші сеанси."))));
    }

    /// <summary>
    /// Builds the notice that a passkey was added to or removed from the account: one added by somebody else would sign them
    /// in without the password, so the owner must hear of it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="name">The passkey's name.</param>
    /// <param name="added">Whether it was added (else removed).</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage PasskeyChanged(User user, string name, bool added, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            added ? Texts.T("До облікового запису КОД додано ключ доступу") : Texts.T("З облікового запису КОД видалено ключ доступу"),
            Texts.T("Безпека"),
            added ? Texts.T("Додано ключ доступу") : Texts.T("Видалено ключ доступу"),
            added
                ? Texts.T("У профілі Вашого облікового запису додано ключ доступу. З ним можна входити до кабінету без пароля й коду з автентифікатора.")
                : Texts.T("У профілі Вашого облікового запису видалено ключ доступу. Увійти з ним більше не можна."),
            [new(Texts.T("Логін"), user.Email!), new(Texts.T("Ключ доступу"), name)],
            null,
            Texts.T("Відкрити налаштування безпеки"),
            siteUrl.TrimEnd('/') + AccountSecurityEmails.SecurityPath,
            Texts.T("Якщо це зробили не Ви, негайно змініть пароль, видаліть незнайомі ключі доступу, завершіть сеанси на інших пристроях і зверніться до адміністратора. Якщо новий пристрій не дає цього зробити, попросіть адміністратора завершити всі Ваші сеанси."))));
    }

    /// <summary>
    /// Builds the e-mail with a one-time activation code.
    /// </summary>
    /// <param name="user">The user who activates the account.</param>
    /// <param name="code">The code.</param>
    /// <param name="lifetime">How long the code is valid.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage ActivationCode(User user, string code, TimeSpan lifetime, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        var minutes = ((int)Math.Ceiling(lifetime.TotalMinutes)).ToString(CultureInfo.InvariantCulture);

        // The code stays out of the subject, which lock screens and mail previews show to anyone nearby.
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Код активації облікового запису КОД"),
            Texts.T("Код підтвердження"),
            Texts.T("Ваш код активації"),
            Texts.T("Введіть цей код на сторінці активації, щоб підтвердити, що пошта належить Вам. Код діє {0} хв і підходить лише один раз.", minutes),
            [],
            null,
            Texts.T("Відкрити сторінку активації"),
            ActivationUrl(siteUrl),
            Texts.T("Нікому не повідомляйте цей код: працівники КОД ніколи його не запитують. Якщо Ви не починали активацію, просто проігноруйте лист — без коду обліковим записом ніхто не скористається."),
            code)));
    }

    /// <summary>
    /// Builds the e-mail with the one-time code that confirms the account's new address (review R1-X01): it goes to an
    /// address nobody proved yet, so it names nobody and says nothing of the account but that it asks for the code.
    /// </summary>
    /// <param name="user">The user (with the address to confirm).</param>
    /// <param name="code">The code.</param>
    /// <param name="lifetime">How long the code is valid.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage EmailConfirmationCode(User user, string code, TimeSpan lifetime, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        var minutes = ((int)Math.Ceiling(lifetime.TotalMinutes)).ToString(CultureInfo.InvariantCulture);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, string.Empty, EmailPriority.Security, new EmailContent(
            Texts.T("Код підтвердження адреси в КОД"),
            Texts.T("Код підтвердження"),
            Texts.T("Підтвердьте нову адресу"),
            Texts.T("Цю адресу вказано для облікового запису в Кабінеті організаційних документів. Введіть код у профілі, щоб підтвердити, що пошта належить Вам. Код діє {0} хв.", minutes),
            [],
            null,
            Texts.T("Відкрити профіль"),
            siteUrl.TrimEnd('/') + ProfilePath,
            Texts.T("Нікому не повідомляйте цей код: працівники КОД ніколи його не запитують. Якщо Ви не користуєтеся КОД, просто проігноруйте лист."),
            code)));
    }

    /// <summary>
    /// Builds the notice to the former address that the e-mail of the account was changed. Only an address the owner
    /// proved (<c>EmailConfirmed</c> before the change) learns the person and the new address; one nobody proved gets the
    /// same notice without them (review R1-Y02: after R1-X01 it got nothing, so a silent change of an unproven address went
    /// unnoticed by its owner again, while a stranger whose address was mistyped learns only that some account left it).
    /// </summary>
    /// <param name="user">The user (already with the new address).</param>
    /// <param name="previousEmail">The former address, which receives the notice.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <param name="previousConfirmed">Whether the owner proved the former address.</param>
    /// <param name="byAdministrator">Whether an administrator changed it (the owner changes it in the profile).</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage EmailChanged(User user, string previousEmail, string siteUrl, bool previousConfirmed, bool byAdministrator = false)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!previousConfirmed)
        {
            return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(previousEmail, string.Empty, EmailPriority.Security, new EmailContent(
                Texts.T("Адресу облікового запису КОД змінено"),
                Texts.T("Безпека"),
                Texts.T("Адресу облікового запису змінено"),
                byAdministrator
                    ? Texts.T("Цю адресу було вказано для облікового запису в Кабінеті організаційних документів. Адміністратор замінив її іншою, тому листи про цей обліковий запис більше не надходитимуть на цю адресу.")
                    : Texts.T("Цю адресу було вказано для облікового запису в Кабінеті організаційних документів. Її замінено іншою в профілі облікового запису, тому листи про нього більше не надходитимуть на цю адресу."),
                [],
                null,
                Texts.T("Відкрити кабінет"),
                siteUrl.TrimEnd('/') + "/",
                Texts.T("Якщо це Ваш обліковий запис і Ви цього не робили, негайно зверніться до адміністратора. Якщо Ви не користуєтеся КОД, просто проігноруйте лист."))));
        }

        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(previousEmail, user.FullName, EmailPriority.Security, new EmailContent(
            Texts.T("Електронну пошту облікового запису КОД змінено"),
            Texts.T("Безпека"),
            Texts.T("Пошту облікового запису змінено"),
            byAdministrator
                ? Texts.T("Адміністратор змінив адресу, якою Ви входите до Кабінету організаційних документів. Листи про обліковий запис більше не надходитимуть на цю адресу.")
                : Texts.T("Для входу до Кабінету організаційних документів тепер використовується інша адреса. Листи про обліковий запис більше не надходитимуть на цю адресу."),
            [new(Texts.T("Нова адреса"), user.Email!)],
            null,
            Texts.T("Відкрити кабінет"),
            siteUrl.TrimEnd('/') + "/",
            Texts.T("Якщо Ви цього не робили, негайно зверніться до адміністратора."))));
    }

    /// <summary>
    /// Builds the notice that wrong second-factor codes (or wrong current passwords) locked the account (review R1-V03):
    /// the owner learns that someone may know the password.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="failures">The wrong answers in a row.</param>
    /// <param name="lockedUntil">The end of the lock.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage SecondFactorLockout(User user, int failures, DateTimeOffset lockedUntil, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Вхід до КОД тимчасово заблоковано"),
            Texts.T("Безпека"),
            Texts.T("Забагато неправильних кодів"),
            Texts.T("Після правильного пароля кілька разів поспіль введено неправильний код автентифікатора (або неправильний поточний пароль), тому вхід тимчасово заблоковано. Кожне наступне блокування триває вдвічі довше."),
            [
                new(Texts.T("Неправильних спроб поспіль"), failures.ToString(CultureInfo.CurrentCulture)),
                new(Texts.T("Заблоковано до"), TimeZoneInfo.ConvertTime(lockedUntil, KyivTime.Zone).ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture)),
            ],
            null,
            Texts.T("Відкрити кабінет"),
            siteUrl.TrimEnd('/') + "/",
            Texts.T("Якщо це були не Ви, хтось може знати Ваш пароль: після розблокування змініть його в профілі або попросіть адміністратора скинути його."))));
    }

    /// <summary>
    /// Builds the notice to an account holding a taxpayer number that another account's owner has just confirmed with a
    /// signature of their key (review R2-W02): this account can no longer sign under it. It names neither the other
    /// account nor the number, nor the moment or the organization (review R2-Y02: an administrator who typed a guessed
    /// number into an account they read learns as little as possible), only what happened and whom to ask; it goes only
    /// to an address its owner proved (<c>SignerTaxNumbers</c>), and the confirmation's audit entry names the accounts
    /// told, so a platform administrator sees who learned it.
    /// </summary>
    /// <param name="user">The user whose account holds the number unconfirmed.</param>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The e-mail in the user's language.</returns>
    public static EmailMessage TaxNumberConfirmedElsewhere(User user, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(user);
        return EmailLayout.InLanguage(user.Language, () => EmailLayout.Render(user.Email!, NameFor(user), EmailPriority.Security, new EmailContent(
            Texts.T("Ваш РНОКПП підтверджено в іншому обліковому записі КОД"),
            Texts.T("Безпека"),
            Texts.T("РНОКПП підтверджено в іншому обліковому записі"),
            Texts.T("Власник ключа з РНОКПП, внесеним у Ваш обліковий запис, підтвердив цей номер своїм підписом в іншому обліковому записі Кабінету організаційних документів. Підписувати з Вашого облікового запису більше не можна."),
            [new(Texts.T("Логін"), user.Email!)],
            null,
            Texts.T("Відкрити кабінет"),
            siteUrl.TrimEnd('/') + "/",
            Texts.T("Якщо цей РНОКПП Ваш і Ви нічого не підтверджували, негайно зверніться до адміністратора всіх організацій: хтось міг підписати Вашим ключем. Якщо номер у Вашій картці внесено помилково, попросіть адміністратора його виправити."))));
    }

    /// <summary>
    /// The name an e-mail to the account's own address gives its recipient: the full name once the owner proved the
    /// address, else none (review R1-X01).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The name, or an empty text.</returns>
    internal static string NameFor(User user) => user.EmailConfirmed ? user.FullName : string.Empty;

    /// <summary>
    /// Builds the address of the activation page.
    /// </summary>
    /// <param name="siteUrl">The public address of the cabinet.</param>
    /// <returns>The address.</returns>
    private static string ActivationUrl(string siteUrl) => siteUrl.TrimEnd('/') + ActivationPath;
}
