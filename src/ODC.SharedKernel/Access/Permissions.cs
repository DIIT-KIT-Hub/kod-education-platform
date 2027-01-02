using System.Collections.Frozen;

namespace ODC.SharedKernel.Access;

/// <summary>
/// Catalog of every permission known to the system.
/// </summary>
public static class Permissions
{
    /// <summary>
    /// Gets all permission definitions in display order.
    /// </summary>
    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Documents.View, AppModule.Documents, "Мої документи", "Перегляд документів, автором або підписантом яких є користувач."),
        new(Documents.ViewUnit, AppModule.Documents, "Документи підрозділу", "Перегляд документів свого підрозділу та всіх вкладених підрозділів."),
        new(Documents.ViewOrganization, AppModule.Documents, "Документи організації", "Перегляд документів усієї організації, у якій користувач обіймає посаду, з усіма її підрозділами."),
        new(Documents.ViewAll, AppModule.Documents, "Усі документи", "Перегляд усіх документів організації, у якій діє посада."),
        new(Documents.Create, AppModule.Documents, "Створення документів", "Завантаження документів і формування маршруту підписання."),
        new(Documents.Sign, AppModule.Documents, "Підписання документів", "Підписання документів електронним підписом у браузері."),
        new(Documents.Manage, AppModule.Documents, "Керування документами", "Архівування та видалення будь-яких доступних документів."),
        new(Documents.ManageRoutes, AppModule.Documents, "Базові маршрути організації", "Створення, зміна та видалення маршрутів підписання, які кабінет пропонує всім, хто створює документи в організації."),
        new(Documents.ManageTypes, AppModule.Documents, "Види документів", "Створення та зміна видів документів організації: їхніх полів, нумерації та маршруту за замовчуванням."),
        new(Documents.Acquaint, AppModule.Documents, "Ознайомлення працівників", "Надсилання підписаних і погоджених документів свого підрозділу та вкладених підрозділів на ознайомлення працівникам, листи ознайомлення й нагадування."),
        new(Documents.Import, AppModule.Documents, "Імпортувати підписані документи", "Перенесення до кабінету документів, підписаних в інших сервісах: сервер перевіряє їхні підписи й показує, що вдалося підтвердити."),
        new(Documents.Resolve, AppModule.Documents, "Давати доручення", "Доручення працівникам за документами підрозділу, у якому діє посада, та вкладених підрозділів."),
        new(Documents.Control, AppModule.Documents, "Контроль виконання доручень", "Перегляд статусу доручень на контролі за доступними документами організації та їх експорт."),
        new(Documents.Register, AppModule.Documents, "Реєстрація документів", "Реєстрація вхідних, вихідних і внутрішніх документів у журналах організації та перегляд цих журналів."),
        new(Documents.ManageJournals, AppModule.Documents, "Журнали реєстрації", "Створення та зміна журналів реєстрації організації: їхніх індексів, порядку та підрозділів."),
        new(Documents.KeepCaseFiles, AppModule.Documents, "Номенклатура справ", "Ведення номенклатури справ, формування справ, експертиза цінності й підготовка актів про знищення документів."),
        new(Documents.Destroy, AppModule.Documents, "Знищення документів", "Погодження актів про знищення документів, строк зберігання яких минув, і правові заборони на знищення."),
        new(Documents.Seal, AppModule.Documents, "Накладати печатку організації", "Накладання електронної печатки організації на документи, маршрут яких просить про це, і журнал використання печатки."),
        new(Counterparties.Manage, AppModule.Documents, "Довідник контрагентів", "Додавання, зміна, імпорт та експорт контрагентів організації з їхніми кодами й контактними особами."),
        new(Appeals.Manage, AppModule.Documents, "Звернення громадян", "Реєстрація звернень громадян і запитів на інформацію, призначення виконавців, продовження строків, закриття, теми, неробочі дні та вилучення персональних даних."),
        new(Deals.Manage, AppModule.Documents, "Угоди", "Створення угод — спільного місця для документів, учасників і листування, — ведення їх учасників і документів, рішення щодо запропонованих файлів, закриття та архів. Учасникам угоди цей дозвіл не потрібен."),
        new(Appeals.View, AppModule.Documents, "Перегляд звернень громадян", "Перегляд звернень громадян і звіту про них у підрозділі, де діє посада, та вкладених підрозділах. Дані заявника видно лише за зверненнями, на які відповідає цей підрозділ."),
        new(Signing.Use, AppModule.Signing, "Підписання та перевірка файлів", "Підписання та перевірка будь-яких файлів у браузері."),
        new(News.Manage, AppModule.News, "Керування новинами", "Створення, редагування та публікація новин, які бачать усі користувачі кабінету в кожній організації."),
        new(Tickets.Manage, AppModule.Tickets, "Опрацювання звернень до підтримки", "Перегляд усіх звернень користувачів (помилки, пропозиції, запитання), відповіді, призначення виконавців і зміна статусу; сповіщення про нові звернення."),
        new(Chats.Use, AppModule.Chats, "Чати", "Особисті та групові чати з колегами в реальному часі: повідомлення, файли й фото."),
        new(Structure.View, AppModule.Structure, "Перегляд структури", "Перегляд організацій, їхніх підрозділів і працівників."),
        new(Structure.Manage, AppModule.Structure, "Керування структурою", "Створення та редагування організацій, підрозділів і типів підрозділів."),
        new(Users.View, AppModule.Users, "Перегляд користувачів", "Перегляд облікових записів користувачів."),
        new(Users.Manage, AppModule.Users, "Керування користувачами", "Створення, редагування та блокування облікових записів, призначення посад."),
        new(Users.Import, AppModule.Users, "Імпорт користувачів", "Масове створення та оновлення облікових записів з файлів XLSX/CSV."),
        new(Users.Export, AppModule.Users, "Експорт користувачів", "Експорт облікових записів у файли XLSX/CSV."),
        new(Users.Security, AppModule.Users, "Безпека облікових записів", "Скидання паролів, автентифікаторів і завершення сеансів користувачів."),
        new(Roles.Manage, AppModule.Administration, "Керування ролями", "Створення ролей та налаштування їхніх дозволів."),
        new(Administration.AllOrganizations, AppModule.Administration, "Адміністрування всіх організацій", "Дозволи керування користувачами та структурою діють в усіх організаціях кабінету, а не лише в організаціях власних посад; створення організацій верхнього рівня та керування каталогом типів підрозділів."),
        new(Integrations.Use, AppModule.Integrations, "Ключі API", "Створення власних ключів API, з якими інші програми працюють з кабінетом від імені користувача в межах обраних дозволів."),
        new(Integrations.Manage, AppModule.Integrations, "Вебхуки організації", "Налаштування адрес інших систем, яким кабінет повідомляє про події з документами організації, і перегляд журналу доставки."),
        new(Audit.View, AppModule.Audit, "Журнал аудиту", "Перегляд журналу дій користувачів і подій безпеки."),
    ];

    /// <summary>
    /// Gets the set of all permission codes for fast validation.
    /// </summary>
    public static FrozenSet<string> Codes { get; } = All.Select(static p => p.Code).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Document management permissions.
    /// </summary>
    public static class Documents
    {
        /// <summary>View own documents (authored or assigned for signing).</summary>
        public const string View = "documents.view";

        /// <summary>View documents of own units and their descendants.</summary>
        public const string ViewUnit = "documents.view.unit";

        /// <summary>View documents of the organizations of own positions, including all their units.</summary>
        public const string ViewOrganization = "documents.view.organization";

        /// <summary>View documents of every organization in the system.</summary>
        public const string ViewAll = "documents.view.all";

        /// <summary>Create documents and signing routes.</summary>
        public const string Create = "documents.create";

        /// <summary>Sign documents with a qualified electronic signature.</summary>
        public const string Sign = "documents.sign";

        /// <summary>Archive and delete any accessible document.</summary>
        public const string Manage = "documents.manage";

        /// <summary>Keep the base signing routes the cabinet offers to every author of the organization.</summary>
        public const string ManageRoutes = "documents.routes";

        /// <summary>Keep the types of documents of the organization: their fields, numbering and default route.</summary>
        public const string ManageTypes = "documents.types";

        /// <summary>Bring completed documents of the units of one's positions to the notice of many people and keep the sheets.</summary>
        public const string Acquaint = "documents.acquaint";

        /// <summary>Bring in documents signed outside the cabinet.</summary>
        public const string Import = "documents.import";

        /// <summary>Give people resolutions on the documents of one's unit and of the units under it.</summary>
        public const string Resolve = "documents.resolve";

        /// <summary>Watch how the resolutions under control are carried out in the organization.</summary>
        public const string Control = "documents.control";

        /// <summary>Register documents in the journals of the organization and read the books.</summary>
        public const string Register = "documents.register";

        /// <summary>Keep the registration journals of the organization.</summary>
        public const string ManageJournals = "documents.journals";

        /// <summary>Keep the nomenclature of cases, file documents, examine them and prepare the acts of destruction.</summary>
        public const string KeepCaseFiles = "documents.casefiles";

        /// <summary>Approve the destruction of documents as the head of the organization, place and lift legal holds.</summary>
        public const string Destroy = "documents.destroy";

        /// <summary>Put the electronic seal of the organization on the documents whose route asks for it.</summary>
        public const string Seal = "documents.seal";
    }

    /// <summary>
    /// Permissions of the directory of counterparties. Whoever creates documents reads it.
    /// </summary>
    public static class Counterparties
    {
        /// <summary>Keep the directory of counterparties and see the taxpayer numbers of its people.</summary>
        public const string Manage = "counterparties.manage";
    }

    /// <summary>
    /// Permissions of the citizens' appeals and the requests for public information. Their executors need none of them.
    /// </summary>
    public static class Appeals
    {
        /// <summary>Register, assign, extend, answer and close appeals, keep their topics and the days nobody works.</summary>
        public const string Manage = "appeals.manage";

        /// <summary>Read the appeals of one's units and their report.</summary>
        public const string View = "appeals.view";
    }

    /// <summary>
    /// Permissions of the deal rooms. Their members need none of them.
    /// </summary>
    public static class Deals
    {
        /// <summary>Create deal rooms, lead them and see those of one's units.</summary>
        public const string Manage = "deals.manage";
    }

    /// <summary>
    /// Stand-alone signing tool permissions.
    /// </summary>
    public static class Signing
    {
        /// <summary>Use the sign and verify tools.</summary>
        public const string Use = "signing.use";
    }

    /// <summary>
    /// News permissions. Every signed-in user reads the news: they are the cabinet's own, the same in every organization.
    /// </summary>
    public static class News
    {
        /// <summary>Create, edit and publish news (cabinet-wide).</summary>
        public const string Manage = "news.manage";
    }

    /// <summary>
    /// Chat permissions.
    /// </summary>
    public static class Chats
    {
        /// <summary>Write in one-to-one and group chats.</summary>
        public const string Use = "chats.use";
    }

    /// <summary>
    /// Request (ticket) permissions. Every signed-in user submits requests and follows their own.
    /// </summary>
    public static class Tickets
    {
        /// <summary>Handle the requests of all users (cabinet-wide).</summary>
        public const string Manage = "tickets.manage";
    }

    /// <summary>
    /// Organizational structure permissions.
    /// </summary>
    public static class Structure
    {
        /// <summary>View the structure and unit staff.</summary>
        public const string View = "structure.view";

        /// <summary>Create and edit organizations, units and unit types.</summary>
        public const string Manage = "structure.manage";
    }

    /// <summary>
    /// User administration permissions.
    /// </summary>
    public static class Users
    {
        /// <summary>View user accounts.</summary>
        public const string View = "users.view";

        /// <summary>Create, edit, block accounts and assign positions.</summary>
        public const string Manage = "users.manage";

        /// <summary>Import accounts from spreadsheets.</summary>
        public const string Import = "users.import";

        /// <summary>Export accounts to spreadsheets.</summary>
        public const string Export = "users.export";

        /// <summary>Reset passwords, authenticators and sessions of other users.</summary>
        public const string Security = "users.security";
    }

    /// <summary>
    /// Role administration permissions.
    /// </summary>
    public static class Roles
    {
        /// <summary>Create roles and edit their permissions.</summary>
        public const string Manage = "roles.manage";
    }

    /// <summary>
    /// Cabinet-wide administration permissions.
    /// </summary>
    public static class Administration
    {
        /// <summary>
        /// Apply the administrative permissions (<see cref="Users"/>, <see cref="Structure.Manage"/>) in every organization
        /// instead of only the organizations of own positions; create top-level organizations and edit the unit type catalog.
        /// </summary>
        public const string AllOrganizations = "administration.all";
    }

    /// <summary>
    /// Permissions of the integrations with other systems.
    /// </summary>
    public static class Integrations
    {
        /// <summary>Create personal API keys and work with them.</summary>
        public const string Use = "integrations.use";

        /// <summary>Set up the organization's webhooks and read their deliveries.</summary>
        public const string Manage = "integrations.manage";
    }

    /// <summary>
    /// Audit permissions.
    /// </summary>
    public static class Audit
    {
        /// <summary>Read the audit trail.</summary>
        public const string View = "audit.view";
    }
}
