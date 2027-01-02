import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import {
    CircleHelp,
    FileText,
    House,
    Bell,
    KeyRound,
    LifeBuoy,
    MessagesSquare,
    Network,
    Newspaper,
    Shield,
    ShieldCheck,
    Signature,
    Sparkles,
    User,
    Webhook,
    type LucideIcon,
} from "lucide-react";

/**
 * A topic of the manual (a subsection with its own anchor).
 */
export interface HelpTopic {
    /** The anchor (unique on the page). */
    readonly id: string;
    /** The title in the heading and the table of contents. */
    readonly title: MessageDescriptor;
    /** What the reader finds on the page, in one sentence: under its title, on the page of its chapter and in the search. */
    readonly summary: MessageDescriptor;
    /** Permissions of which one is needed to use the feature; empty: those of its chapter. */
    readonly permissions: readonly string[];
}

/**
 * A chapter of the manual: one module of the cabinet.
 */
export interface HelpChapter {
    /** The anchor (unique on the page). */
    readonly id: string;
    /** The title. */
    readonly title: MessageDescriptor;
    /** The icon. */
    readonly icon: LucideIcon;
    /** One sentence about the module. */
    readonly summary: MessageDescriptor;
    /** Permissions of which one opens the module (the same as the route of the module); empty for everyone. */
    readonly permissions: readonly string[];
    /** The topics in reading order. */
    readonly topics: readonly HelpTopic[];
}

/**
 * The table of contents of the manual. The chapters of both languages use these anchors.
 */
export const helpChapters: readonly HelpChapter[] = [
    {
        id: "intro",
        title: msg({ message: "Початок роботи", context: "help" }),
        icon: Sparkles,
        summary: msg({ message: "Що таке КОД, як улаштовано інтерфейс і від чого залежить, що Ви бачите.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "intro-about",
                title: msg({ message: "Що таке Кабінет організаційних документів", context: "help" }),
                summary: msg({ message: "Що можна робити в кабінеті та з чого почати новому користувачу.", context: "help" }),
                permissions: [],
            },
            {
                id: "intro-interface",
                title: msg({ message: "Як улаштовано інтерфейс", context: "help" }),
                summary: msg({ message: "Меню, мова й тема, таблиці, дати та підтвердження дій.", context: "help" }),
                permissions: [],
            },
            {
                id: "intro-access",
                title: msg({ message: "Ролі та доступ", context: "help" }),
                summary: msg({ message: "Від чого залежить, які розділи й документи Вам відкрито.", context: "help" }),
                permissions: [],
            },
            {
                id: "intro-organizations",
                title: msg({ message: "Робота в кількох організаціях", context: "help" }),
                summary: msg({ message: "Як перемикатися між організаціями та що Ви бачите в кожній із них.", context: "help" }),
                permissions: [],
            },
            {
                id: "exchange",
                title: msg({ message: "Файли та імпорт", context: "help" }),
                summary: msg({
                    message: "Як зберегти перелік в Excel, PDF чи CSV, додати дані з файлу та де чекають великі файли.",
                    context: "help",
                }),
                permissions: [],
            },
            {
                id: "intro-glossary",
                title: msg({ message: "Словник термінів", context: "help" }),
                summary: msg({ message: "Що означають слова, які трапляються в кабінеті та довідці.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "account",
        title: msg({ message: "Вхід і безпека облікового запису", context: "help" }),
        icon: ShieldCheck,
        summary: msg({ message: "Активація, вхід, резервні коди, паролі та вихід із кабінету.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "account-activation",
                title: msg({ message: "Активація облікового запису", context: "help" }),
                summary: msg({
                    message: "Як увійти вперше: код з електронної пошти, власний пароль, застосунок-автентифікатор і фото.",
                    context: "help",
                }),
                permissions: [],
            },
            {
                id: "account-sign-in",
                title: msg({ message: "Вхід до кабінету", context: "help" }),
                summary: msg({ message: "Вхід із паролем і кодом автентифікатора або з ключем доступу.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-recovery",
                title: msg({ message: "Вхід за резервним кодом", context: "help" }),
                summary: msg({ message: "Як увійти, коли телефону з автентифікатором немає під рукою.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-lockout",
                title: msg({ message: "Невдалі спроби та блокування", context: "help" }),
                summary: msg({ message: "Чому кабінет просить зачекати й коли можна спробувати знову.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-forgot",
                title: msg({ message: "Якщо забули пароль або змінили телефон", context: "help" }),
                summary: msg({ message: "До кого звернутися та що зробити, щоб повернути доступ.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-change-password",
                title: msg({ message: "Зміна пароля", context: "help" }),
                summary: msg({ message: "Яким має бути пароль і що станеться після зміни.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-sessions",
                title: msg({ message: "Тривалість сеансу та вихід із кабінету", context: "help" }),
                summary: msg({ message: "Скільки триває сеанс, коли кабінет завершує його сам і як вийти.", context: "help" }),
                permissions: [],
            },
            {
                id: "account-security-tips",
                title: msg({ message: "Поради з безпеки", context: "help" }),
                summary: msg({ message: "Як захистити обліковий запис і ключ підпису.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "home",
        title: msg({ message: "Головна сторінка", context: "help" }),
        icon: House,
        summary: msg({ message: "Що чекає на Вашу дію, показники документів і свіжі новини.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "home-overview",
                title: msg({ message: "Що показує головна сторінка", context: "help" }),
                summary: msg({ message: "Документи, що чекають на Ваш підпис, новини та швидкі дії.", context: "help" }),
                permissions: [],
            },
            {
                id: "home-indicators",
                title: msg({ message: "Показники документів", context: "help" }),
                summary: msg({ message: "Що рахує кожен показник і куди він веде.", context: "help" }),
                permissions: ["documents.view"],
            },
        ],
    },
    {
        id: "documents",
        title: msg({ message: "Документи", context: "help" }),
        icon: FileText,
        summary: msg({ message: "Створення, маршрут підписання, підпис, відмова й архів.", context: "help" }),
        permissions: ["documents.view"],
        topics: [
            {
                id: "documents-list",
                title: msg({ message: "Реєстр документів", context: "help" }),
                summary: msg({ message: "Вкладки, пошук, фільтри та перехід до документа.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-filters",
                title: msg({ message: "Фільтри та експорт реєстру", context: "help" }),
                summary: msg({
                    message: "Як відібрати документи за датою, автором, підрозділом чи людиною та зберегти список у файл.",
                    context: "help",
                }),
                permissions: [],
            },
            {
                id: "documents-lifecycle",
                title: msg({ message: "Статуси документа", context: "help" }),
                summary: msg({ message: "Що означає кожен статус і що можна зробити далі.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-create",
                title: msg({ message: "Створення документа", context: "help" }),
                summary: msg({ message: "Як додати файл, заповнити реквізити й надіслати документ за маршрутом.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-capture",
                title: msg({ message: "Дані з файлу", context: "help" }),
                summary: msg({ message: "Як кабінет підказує номер, дату, контрагента й суму з тексту документа.", context: "help" }),
                permissions: ["documents.create", "documents.register"],
            },
            {
                id: "documents-fields",
                title: msg({ message: "Власні поля, теги та зв'язки", context: "help" }),
                summary: msg({
                    message: "Як заповнити поля виду документа, додати слова для пошуку й пов'язати документи.",
                    context: "help",
                }),
                permissions: [],
            },
            {
                id: "documents-templates",
                title: msg({ message: "Шаблони документів", context: "help" }),
                summary: msg({ message: "Як створити документ із шаблону й підготувати власний шаблон у форматі DOCX.", context: "help" }),
                permissions: ["documents.create", "documents.types"],
            },
            {
                id: "documents-text",
                title: msg({ message: "Документ, набраний у кабінеті", context: "help" }),
                summary: msg({ message: "Як написати документ просто в кабінеті й отримати готовий PDF.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-counterparties",
                title: msg({ message: "Контрагенти", context: "help" }),
                summary: msg({ message: "Як указати, з ким пов'язаний документ, і знайти всі документи з ним.", context: "help" }),
                permissions: ["documents.create", "counterparties.manage"],
            },
            {
                id: "documents-counterparties-directory",
                title: msg({ message: "Довідник контрагентів", context: "help" }),
                summary: msg({ message: "Як додавати, змінювати й імпортувати організації та людей із файлу XLSX.", context: "help" }),
                permissions: ["counterparties.manage"],
            },
            {
                id: "documents-registration",
                title: msg({ message: "Реєстрація документів у журналах", context: "help" }),
                summary: msg({
                    message: "Як зареєструвати вхідний, вихідний чи внутрішній документ і знайти його за індексом.",
                    context: "help",
                }),
                permissions: ["documents.register", "documents.manage"],
            },
            {
                id: "documents-contracts",
                title: msg({ message: "Реєстр договорів", context: "help" }),
                summary: msg({
                    message: "Як вести умови договорів, стежити за строками й переносити зміни з додаткових угод.",
                    context: "help",
                }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-deals",
                title: msg({ message: "Угоди", context: "help" }),
                summary: msg({
                    message: "Як зібрати документи, обговорення й людей спільної справи, зокрема з інших організацій.",
                    context: "help",
                }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-appeals",
                title: msg({ message: "Звернення громадян", context: "help" }),
                summary: msg({ message: "Як реєструвати листи людей, стежити за строком відповіді та скласти звіт.", context: "help" }),
                permissions: ["appeals.view", "appeals.manage"],
            },
            {
                id: "documents-annexes",
                title: msg({ message: "Документ із додатками", context: "help" }),
                summary: msg({ message: "Як додати до документа інші файли й підписати їх усі за один раз.", context: "help" }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-route",
                title: msg({ message: "Маршрут документа", context: "help" }),
                summary: msg({ message: "Хто погоджує, підписує й читає документ і в якій послідовності.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-saved-routes",
                title: msg({ message: "Збережені маршрути", context: "help" }),
                summary: msg({ message: "Як зберегти етапи та учасників і використати їх знову.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-addressees",
                title: msg({ message: "Посади та групи в маршруті", context: "help" }),
                summary: msg({ message: "Як адресувати етап посаді або групі, щоб діяв будь-хто з неї.", context: "help" }),
                permissions: ["documents.create", "documents.routes"],
            },
            {
                id: "documents-external",
                title: msg({ message: "Підписант без облікового запису", context: "help" }),
                summary: msg({ message: "Як запросити людину поза кабінетом підписати документ своїм ключем.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-deadlines",
                title: msg({ message: "Строки етапів", context: "help" }),
                summary: msg({ message: "Як обмежити час на підпис чи погодження і що робити, коли він минув.", context: "help" }),
                permissions: ["documents.create", "documents.manage"],
            },
            {
                id: "documents-resolutions",
                title: msg({ message: "Доручення", context: "help" }),
                summary: msg({ message: "Як поставити завдання за документом, відзвітувати про нього та прийняти звіт.", context: "help" }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-control",
                title: msg({ message: "Контроль виконання", context: "help" }),
                summary: msg({ message: "Де побачити, що виконано вчасно, а що прострочено, і за ким.", context: "help" }),
                permissions: ["documents.control", "documents.manage"],
            },
            {
                id: "documents-card",
                title: msg({ message: "Сторінка документа", context: "help" }),
                summary: msg({ message: "Реквізити, файл, маршрут і підписи в одному місці.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-comments",
                title: msg({ message: "Коментарі до документа", context: "help" }),
                summary: msg({ message: "Як обговорити документ і хто бачить написане.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-history",
                title: msg({ message: "Історія та перегляди документа", context: "help" }),
                summary: msg({ message: "Що відбувалося з документом, хто його відкривав і завантажував.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-edit",
                title: msg({ message: "Редагування чернетки та відхиленого документа", context: "help" }),
                summary: msg({ message: "Що можна змінити та що станеться з наявними підписами.", context: "help" }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-sign",
                title: msg({ message: "Підписання документа", context: "help" }),
                summary: msg({ message: "Як підписати документ своїм ключем, коли настала Ваша черга.", context: "help" }),
                permissions: ["documents.sign"],
            },
            {
                id: "documents-reject",
                title: msg({ message: "Відмова в підписанні", context: "help" }),
                summary: msg({ message: "Як відмовитися підписувати документ і що буде далі.", context: "help" }),
                permissions: ["documents.sign"],
            },
            {
                id: "documents-decide",
                title: msg({ message: "Погодження та ознайомлення", context: "help" }),
                summary: msg({ message: "Як погодити або відхилити документ чи підтвердити, що Ви його прочитали.", context: "help" }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-acquaintance",
                title: msg({ message: "Ознайомлення з документом", context: "help" }),
                summary: msg({
                    message: "Як підтвердити, що Ви прочитали готовий документ, і дати його прочитати працівникам.",
                    context: "help",
                }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-seal",
                title: msg({ message: "Електронна печатка організації", context: "help" }),
                summary: msg({ message: "Як додати печатку до маршруту, накласти її та знайти в журналі.", context: "help" }),
                permissions: ["documents.create", "documents.seal", "audit.view"],
            },
            {
                id: "documents-several",
                title: msg({ message: "Підписання кількох документів", context: "help" }),
                summary: msg({ message: "Як підписати, погодити або прочитати до 50 документів за один раз.", context: "help" }),
                permissions: ["documents.view"],
            },
            {
                id: "documents-author",
                title: msg({ message: "Надсилання та відкликання", context: "help" }),
                summary: msg({
                    message: "Як надіслати чернетку за маршрутом, відкликати документ або надіслати його знову.",
                    context: "help",
                }),
                permissions: ["documents.create"],
            },
            {
                id: "documents-files",
                title: msg({ message: "Завантаження файлу та підписів", context: "help" }),
                summary: msg({ message: "Як отримати файл документа, окремий підпис або документ з усіма підписами.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-sheet",
                title: msg({ message: "Аркуш підписів і перевірка за QR-кодом", context: "help" }),
                summary: msg({ message: "Як надрукувати відомості про підписи та як перевірити паперову копію.", context: "help" }),
                permissions: [],
            },
            {
                id: "documents-import",
                title: msg({ message: "Імпорт підписаних документів", context: "help" }),
                summary: msg({
                    message: "Як перенести до кабінету документи, підписані в інших сервісах, і що означають результати перевірки.",
                    context: "help",
                }),
                permissions: ["documents.import"],
            },
            {
                id: "documents-annulment",
                title: msg({ message: "Анулювання документа за згодою сторін", context: "help" }),
                summary: msg({ message: "Як припинити дію підписаного документа, коли всі, хто його підписав, згодні.", context: "help" }),
                permissions: ["documents.create", "documents.manage"],
            },
            {
                id: "documents-archive",
                title: msg({ message: "Архівування та видалення", context: "help" }),
                summary: msg({ message: "Що можна видалити, що — лише архівувати, і як повернути документ з архіву.", context: "help" }),
                permissions: ["documents.create", "documents.manage"],
            },
            {
                id: "documents-cases",
                title: msg({ message: "Номенклатура та справи", context: "help" }),
                summary: msg({
                    message: "Як вести перелік справ, розкладати до них документи й передавати справи до архіву.",
                    context: "help",
                }),
                permissions: ["documents.casefiles"],
            },
            {
                id: "documents-destruction",
                title: msg({ message: "Знищення документів за актом", context: "help" }),
                summary: msg({ message: "Як скласти, погодити й виконати акт, коли строк зберігання минув.", context: "help" }),
                permissions: ["documents.casefiles", "documents.destroy"],
            },
            {
                id: "documents-reassignment",
                title: msg({ message: "Заміна учасника в документах", context: "help" }),
                summary: msg({
                    message: "Як передати іншій людині всі документи, що чекають на працівника, який звільнився.",
                    context: "help",
                }),
                permissions: ["documents.manage"],
            },
            {
                id: "documents-overview",
                title: msg({ message: "Огляд документів", context: "help" }),
                summary: msg({ message: "Де зупинилися документи, на кого вони чекають і скільки часу займає маршрут.", context: "help" }),
                permissions: ["documents.manage"],
            },
            {
                id: "documents-visibility",
                title: msg({ message: "Хто бачить документ", context: "help" }),
                summary: msg({ message: "Кому відкрито документ і чиї документи бачите Ви.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "signing",
        title: msg({ message: "Підписання та перевірка файлів", context: "help" }),
        icon: Signature,
        summary: msg({ message: "Підпис будь-яких файлів у браузері, формати, ключі та перевірка підписів.", context: "help" }),
        permissions: ["signing.use"],
        topics: [
            {
                id: "signing-how",
                title: msg({ message: "Як працює електронний підпис", context: "help" }),
                summary: msg({ message: "Що відбувається з ключем, файлом і РНОКПП під час підписання.", context: "help" }),
                permissions: [],
            },
            {
                id: "signing-keys",
                title: msg({ message: "Ключі та надавачі", context: "help" }),
                summary: msg({ message: "Які ключі підходять, де їх отримати та як їх зберігати.", context: "help" }),
                permissions: [],
            },
            {
                id: "signing-wizard",
                title: msg({ message: "Підписання файлів", context: "help" }),
                summary: msg({ message: "Як підписати власні файли, які не є документами кабінету.", context: "help" }),
                permissions: ["signing.use"],
            },
            {
                id: "signing-formats",
                title: msg({ message: "Формати та рівні підпису", context: "help" }),
                summary: msg({ message: "Який формат і рівень обрати та чим вони відрізняються.", context: "help" }),
                permissions: [],
            },
            {
                id: "signing-verify",
                title: msg({ message: "Перевірка підпису", context: "help" }),
                summary: msg({ message: "Як дізнатися, хто й коли підписав файл і чи чинний підпис.", context: "help" }),
                permissions: ["signing.use"],
            },
            {
                id: "signing-problems",
                title: msg({ message: "Помилки підписання та перевірки", context: "help" }),
                summary: msg({ message: "Що означає повідомлення про помилку та що робити.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "news",
        title: msg({ message: "Новини", context: "help" }),
        icon: Newspaper,
        summary: msg({ message: "Читання новин, обговорення та публікація.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "news-read",
                title: msg({ message: "Читання новин", context: "help" }),
                summary: msg({ message: "Де шукати новини та як відкрити фото на весь екран.", context: "help" }),
                permissions: [],
            },
            {
                id: "news-discussion",
                title: msg({ message: "Реакції та коментарі", context: "help" }),
                summary: msg({ message: "Як відреагувати на новину, написати коментар або відповісти.", context: "help" }),
                permissions: [],
            },
            {
                id: "news-list",
                title: msg({ message: "Керування новинами", context: "help" }),
                summary: msg({ message: "Чернетки, публікація, закріплення та видалення новин.", context: "help" }),
                permissions: ["news.manage"],
            },
            {
                id: "news-editor",
                title: msg({ message: "Створення та редагування новини", context: "help" }),
                summary: msg({ message: "Як підготувати новину, опублікувати її та виправити.", context: "help" }),
                permissions: ["news.manage"],
            },
            {
                id: "news-formatting",
                title: msg({ message: "Форматування тексту, фото та галереї", context: "help" }),
                summary: msg({ message: "Заголовки, списки, посилання, фото та галереї в тексті новини.", context: "help" }),
                permissions: ["news.manage"],
            },
        ],
    },
    {
        id: "chats",
        title: msg({ message: "Чати", context: "help" }),
        icon: MessagesSquare,
        summary: msg({ message: "Спілкування наодинці та в групі: повідомлення, файли, учасники.", context: "help" }),
        permissions: ["chats.use"],
        topics: [
            {
                id: "chats-start",
                title: msg({ message: "Список чатів і новий чат", context: "help" }),
                summary: msg({ message: "Як знайти чат і почати розмову з колегою.", context: "help" }),
                permissions: ["chats.use"],
            },
            {
                id: "chats-write",
                title: msg({ message: "Повідомлення, форматування та файли", context: "help" }),
                summary: msg({ message: "Як форматувати текст і додавати файли та фото.", context: "help" }),
                permissions: ["chats.use"],
            },
            {
                id: "chats-actions",
                title: msg({ message: "Дії з повідомленнями", context: "help" }),
                summary: msg({ message: "Реакції, пересилання, зміна та позначки прочитання.", context: "help" }),
                permissions: ["chats.use"],
            },
            {
                id: "chats-groups",
                title: msg({ message: "Групові чати та учасники", context: "help" }),
                summary: msg({ message: "Як створити групу, додати людей і вийти з неї.", context: "help" }),
                permissions: ["chats.use"],
            },
            {
                id: "chats-delete",
                title: msg({ message: "Видалення чатів і повідомлень", context: "help" }),
                summary: msg({ message: "Що зникає лише у Вас, а що — в усіх.", context: "help" }),
                permissions: ["chats.use"],
            },
            {
                id: "chats-privacy",
                title: msg({ message: "Хто бачить чати і файли", context: "help" }),
                summary: msg({ message: "Кому відкрито листування та вкладені файли.", context: "help" }),
                permissions: ["chats.use"],
            },
        ],
    },
    {
        id: "requests",
        title: msg({ message: "Підтримка", context: "help" }),
        icon: LifeBuoy,
        summary: msg({ message: "Як написати в підтримку та стежити за відповіддю.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "requests-new",
                title: msg({ message: "Нове звернення до підтримки", context: "help" }),
                summary: msg({ message: "Як повідомити про помилку, поставити запитання або щось запропонувати.", context: "help" }),
                permissions: [],
            },
            {
                id: "requests-follow",
                title: msg({ message: "Відповіді, статуси та закриття", context: "help" }),
                summary: msg({ message: "Де читати відповіді підтримки, що означають статуси та як закрити звернення.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "notifications",
        title: msg({ message: "Сповіщення", context: "help" }),
        icon: Bell,
        summary: msg({ message: "Про що повідомляє кабінет, як переглянути й очистити список.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "notifications-kinds",
                title: msg({ message: "Про що приходять сповіщення", context: "help" }),
                summary: msg({ message: "Події, про які Ви отримуєте сповіщення.", context: "help" }),
                permissions: [],
            },
            {
                id: "notifications-panel",
                title: msg({ message: "Панель і сторінка сповіщень", context: "help" }),
                summary: msg({ message: "Як прочитати, позначити прочитаними та видалити сповіщення.", context: "help" }),
                permissions: [],
            },
            {
                id: "notifications-email",
                title: msg({ message: "Листи про сповіщення", context: "help" }),
                summary: msg({ message: "Які сповіщення надходять на пошту, коли саме та як від них відмовитися.", context: "help" }),
                permissions: [],
            },
            {
                id: "notifications-devices",
                title: msg({ message: "Сповіщення на екрані й у Telegram", context: "help" }),
                summary: msg({
                    message: "Як дізнаватися про завдання, не відкриваючи кабінету, і що буде видно в сповіщенні.",
                    context: "help",
                }),
                permissions: [],
            },
        ],
    },
    {
        id: "structure",
        title: msg({ message: "Структура", context: "help" }),
        icon: Network,
        summary: msg({ message: "Організації, підрозділи, працівники та типи підрозділів.", context: "help" }),
        permissions: ["structure.view", "structure.manage"],
        topics: [
            {
                id: "structure-view",
                title: msg({ message: "Дерево організацій і підрозділів", context: "help" }),
                summary: msg({ message: "Як знайти підрозділ і побачити, що чому підпорядковано.", context: "help" }),
                permissions: ["structure.view"],
            },
            {
                id: "structure-organizations",
                title: msg({ message: "Кілька організацій в одному кабінеті", context: "help" }),
                summary: msg({ message: "Що спільне для всіх організацій, а що в кожної своє.", context: "help" }),
                permissions: ["structure.view"],
            },
            {
                id: "structure-unit",
                title: msg({ message: "Сторінка підрозділу та працівники", context: "help" }),
                summary: msg({ message: "Керівник, працівники та вкладені підрозділи.", context: "help" }),
                permissions: ["structure.view"],
            },
            {
                id: "structure-manage",
                title: msg({ message: "Керування організаціями та підрозділами", context: "help" }),
                summary: msg({ message: "Як створити, змінити, перенести або закрити підрозділ.", context: "help" }),
                permissions: ["structure.manage"],
            },
            {
                id: "structure-types",
                title: msg({ message: "Типи підрозділів", context: "help" }),
                summary: msg({ message: "Як назвати підрозділи так, як заведено у Вашій організації.", context: "help" }),
                permissions: ["structure.manage"],
            },
        ],
    },
    {
        id: "profile",
        title: msg({ message: "Профіль", context: "help" }),
        icon: User,
        summary: msg({ message: "Особисті дані, фото, оформлення, способи входу та інші пристрої.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "profile-overview",
                title: msg({ message: "Мій профіль", context: "help" }),
                summary: msg({ message: "Де змінити свої дані, мову, тему та кольори кабінету.", context: "help" }),
                permissions: [],
            },
            {
                id: "profile-photo",
                title: msg({ message: "Фото профілю", context: "help" }),
                summary: msg({ message: "Як додати або замінити фото й обрати його частину.", context: "help" }),
                permissions: [],
            },
            {
                id: "profile-absence",
                title: msg({ message: "Відсутність і заступник", context: "help" }),
                summary: msg({ message: "Як записати відпустку й обрати, хто діятиме за документами замість Вас.", context: "help" }),
                permissions: [],
            },
            {
                id: "profile-security",
                title: msg({ message: "Способи входу", context: "help" }),
                summary: msg({ message: "Пароль, застосунок-автентифікатор, резервні коди та ключі доступу.", context: "help" }),
                permissions: [],
            },
            {
                id: "profile-sessions",
                title: msg({ message: "Вихід на інших пристроях", context: "help" }),
                summary: msg({ message: "Як завершити сеанси на всіх інших пристроях.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "integrations",
        title: msg({ message: "Інтеграції", context: "help" }),
        icon: Webhook,
        summary: msg({ message: "Як з'єднати кабінет з іншими програмами організації.", context: "help" }),
        permissions: ["integrations.use", "integrations.manage", "users.manage"],
        topics: [
            {
                id: "integrations-keys",
                title: msg({ message: "Ключі API", context: "help" }),
                summary: msg({ message: "Як дати програмі доступ до документів від свого імені й вчасно його забрати.", context: "help" }),
                permissions: ["integrations.use"],
            },
            {
                id: "integrations-assistants",
                title: msg({ message: "ШІ-асистенти (MCP)", context: "help" }),
                summary: msg({ message: "Як дозволити ШІ-асистентові читати Ваші документи, нічого не змінюючи.", context: "help" }),
                permissions: ["integrations.use"],
            },
            {
                id: "integrations-webhooks",
                title: msg({ message: "Вебхуки", context: "help" }),
                summary: msg({ message: "Як повідомляти іншу систему про події з документами організації.", context: "help" }),
                permissions: ["integrations.manage"],
            },
            {
                id: "integrations-provisioning",
                title: msg({ message: "Облікові записи із системи організації", context: "help" }),
                summary: msg({
                    message: "Як Entra ID, Okta чи інша система сама створює й блокує облікові записи (SCIM).",
                    context: "help",
                }),
                permissions: ["users.manage"],
            },
        ],
    },
    {
        id: "admin",
        title: msg({ message: "Адміністрування", context: "help" }),
        icon: Shield,
        summary: msg({ message: "Користувачі, ролі, організації, звернення до підтримки та журнал аудиту.", context: "help" }),
        permissions: [
            "users.view",
            "users.import",
            "users.export",
            "roles.manage",
            "structure.manage",
            "documents.types",
            "documents.journals",
            "appeals.manage",
            "news.manage",
            "audit.view",
            "tickets.manage",
            "administration.all",
        ],
        topics: [
            {
                id: "admin-overview",
                title: msg({ message: "Панель адміністрування", context: "help" }),
                summary: msg({ message: "Що є на панелі та які розділи Вам відкрито.", context: "help" }),
                permissions: [],
            },
            {
                id: "admin-scope",
                title: msg({ message: "Адміністрування в межах організацій", context: "help" }),
                summary: msg({
                    message: "Що може змінювати адміністратор однієї організації, а що — лише адміністратор усіх організацій.",
                    context: "help",
                }),
                permissions: ["users.view", "structure.manage"],
            },
            {
                id: "admin-users-list",
                title: msg({ message: "Список користувачів", context: "help" }),
                summary: msg({ message: "Як знайти працівника, відфільтрувати список і відкрити картку.", context: "help" }),
                permissions: ["users.view"],
            },
            {
                id: "admin-users-create",
                title: msg({ message: "Створення облікового запису", context: "help" }),
                summary: msg({ message: "Як додати працівника й надіслати запрошення.", context: "help" }),
                permissions: ["users.manage"],
            },
            {
                id: "admin-users-edit",
                title: msg({ message: "Особисті дані та посади", context: "help" }),
                summary: msg({ message: "Як змінити дані, посади та ролі працівника.", context: "help" }),
                permissions: ["users.manage"],
            },
            {
                id: "admin-users-overrides",
                title: msg({ message: "Індивідуальні дозволи", context: "help" }),
                summary: msg({ message: "Як надати або заборонити один дозвіл окремій людині.", context: "help" }),
                permissions: ["roles.manage"],
            },
            {
                id: "admin-users-security",
                title: msg({ message: "Блокування та скидання доступу", context: "help" }),
                summary: msg({
                    message: "Що робити, коли людина втратила доступ, звільнилася або її обліковий запис під загрозою.",
                    context: "help",
                }),
                permissions: ["users.manage", "users.security"],
            },
            {
                id: "admin-import",
                title: msg({ message: "Імпорт користувачів", context: "help" }),
                summary: msg({ message: "Як додати або оновити багатьох користувачів із файлу XLSX чи CSV.", context: "help" }),
                permissions: ["users.import"],
            },
            {
                id: "admin-export",
                title: msg({ message: "Експорт користувачів", context: "help" }),
                summary: msg({ message: "Як вивантажити список користувачів у XLSX або CSV.", context: "help" }),
                permissions: ["users.export"],
            },
            {
                id: "admin-roles",
                title: msg({ message: "Ролі та їхні дозволи", context: "help" }),
                summary: msg({ message: "Як створити роль і вирішити, що вона дозволяє.", context: "help" }),
                permissions: ["roles.manage"],
            },
            {
                id: "admin-organizations",
                title: msg({ message: "Організації: створення, статус, видалення", context: "help" }),
                summary: msg({
                    message: "Як створити організацію, перевірити її статус, призупинити, відновити або видалити.",
                    context: "help",
                }),
                permissions: ["administration.all"],
            },
            {
                id: "admin-sign-in-providers",
                title: msg({ message: "Вхід через провайдера організації", context: "help" }),
                summary: msg({
                    message: "Як під'єднати Entra ID, Google Workspace, Keycloak або каталог LDAP, щоб люди входили без пароля КОД.",
                    context: "help",
                }),
                permissions: ["administration.all"],
            },
            {
                id: "admin-backups",
                title: msg({ message: "Резервні копії", context: "help" }),
                summary: msg({ message: "Як перевірити, чи є свіжі копії даних, і замовити нову.", context: "help" }),
                permissions: ["administration.all"],
            },
            {
                id: "admin-maintenance",
                title: msg({ message: "Обслуговування кабінету", context: "help" }),
                summary: msg({ message: "Як попередити людей про роботи, обмежити доступ і знову все відкрити.", context: "help" }),
                permissions: ["administration.all"],
            },
            {
                id: "admin-document-types",
                title: msg({ message: "Види документів", context: "help" }),
                summary: msg({ message: "Як налаштувати поля, номер і маршрут для наказів, договорів та інших видів.", context: "help" }),
                permissions: ["documents.types"],
            },
            {
                id: "admin-document-packs",
                title: msg({ message: "Готові набори видів документів", context: "help" }),
                summary: msg({ message: "Як за один раз додати кадрові документи або документи закладу освіти.", context: "help" }),
                permissions: ["documents.types"],
            },
            {
                id: "admin-letterheads",
                title: msg({ message: "Бланки документів", context: "help" }),
                summary: msg({ message: "Як підготувати бланк організації й обрати його для виду документа.", context: "help" }),
                permissions: ["documents.types"],
            },
            {
                id: "admin-registration-journals",
                title: msg({ message: "Налаштування журналів реєстрації", context: "help" }),
                summary: msg({ message: "Як створити журнал, задати шаблон індексу й обмежити його підрозділами.", context: "help" }),
                permissions: ["documents.journals"],
            },
            {
                id: "admin-appeals",
                title: msg({ message: "Довідники для звернень громадян", context: "help" }),
                summary: msg({ message: "Як підготувати теми, неробочі дні та дозволи.", context: "help" }),
                permissions: ["appeals.manage"],
            },
            {
                id: "admin-requests",
                title: msg({ message: "Опрацювання звернень до підтримки", context: "help" }),
                summary: msg({ message: "Як відповідати на звернення до підтримки, призначати їх і змінювати статус.", context: "help" }),
                permissions: ["tickets.manage"],
            },
            {
                id: "admin-audit",
                title: msg({ message: "Журнал аудиту", context: "help" }),
                summary: msg({ message: "Як дізнатися, хто, що й коли змінив.", context: "help" }),
                permissions: ["audit.view"],
            },
            {
                id: "admin-hierarchy",
                title: msg({ message: "Межі повноважень адміністраторів", context: "help" }),
                summary: msg({ message: "Чому деякі облікові записи й дії недоступні адміністратору.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "roles",
        title: msg({ message: "Ролі та дозволи", context: "help" }),
        icon: KeyRound,
        summary: msg({ message: "Що дає кожен дозвіл і кожна стандартна роль.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "roles-permissions",
                title: msg({ message: "Перелік дозволів", context: "help" }),
                summary: msg({ message: "Усі дозволи кабінету за розділами з позначкою тих, що маєте Ви.", context: "help" }),
                permissions: [],
            },
            {
                id: "roles-system",
                title: msg({ message: "Стандартні ролі", context: "help" }),
                summary: msg({ message: "Ролі, з якими починає працювати кабінет, та їхні дозволи.", context: "help" }),
                permissions: [],
            },
        ],
    },
    {
        id: "faq",
        title: msg({ message: "Запитання та відповіді", context: "help" }),
        icon: CircleHelp,
        summary: msg({ message: "Короткі відповіді та куди звернутися по допомогу.", context: "help" }),
        permissions: [],
        topics: [
            {
                id: "faq-common",
                title: msg({ message: "Часті запитання", context: "help" }),
                summary: msg({ message: "Відповіді на запитання, які ставлять найчастіше.", context: "help" }),
                permissions: [],
            },
            {
                id: "faq-support",
                title: msg({ message: "Куди звертатися по допомогу", context: "help" }),
                summary: msg({ message: "Хто допоможе з доступом, підписом або помилкою.", context: "help" }),
                permissions: [],
            },
        ],
    },
];

/**
 * Finds a chapter.
 * @param id The chapter.
 * @returns The chapter, or undefined for an unknown one.
 */
export function findChapter(id: string): HelpChapter | undefined {
    return helpChapters.find((chapter) => chapter.id === id);
}

/**
 * A topic with its chapter, in reading order.
 */
export interface HelpEntry {
    /** The chapter. */
    readonly chapter: HelpChapter;
    /** The topic. */
    readonly topic: HelpTopic;
}

/**
 * Every topic of the manual in reading order.
 */
export const helpEntries: readonly HelpEntry[] = helpChapters.flatMap((chapter) => chapter.topics.map((topic) => ({ chapter, topic })));

/**
 * The permissions a page needs: its own, else those of its chapter (a page of a module is no more open than the module).
 * The navigation's lock and the page's access badge both use it.
 * @param entry The page with its chapter.
 * @returns Permissions of which one is needed; empty for everyone.
 */
export function requiredPermissions(entry: HelpEntry): readonly string[] {
    return entry.topic.permissions.length > 0 ? entry.topic.permissions : entry.chapter.permissions;
}

/**
 * Finds a topic with its chapter.
 * @param id The topic.
 * @returns The entry, or undefined for an unknown topic.
 */
export function findEntry(id: string): HelpEntry | undefined {
    return helpEntries.find((entry) => entry.topic.id === id);
}

/**
 * The topics before and after one (the "previous / next" links at the end of a page).
 * @param id The topic.
 * @returns The neighbours; undefined at the ends.
 */
export function neighboursOf(id: string): { readonly previous?: HelpEntry; readonly next?: HelpEntry } {
    const index = helpEntries.findIndex((entry) => entry.topic.id === id);
    return { previous: index > 0 ? helpEntries[index - 1] : undefined, next: index >= 0 ? helpEntries[index + 1] : undefined };
}

/**
 * Reads the anchor of an address.
 * @param hash The hash of the address (with "#").
 * @returns The anchor; as it is written when it is not encoded correctly (a link cut off in the middle).
 */
export function anchorOf(hash: string): string {
    const anchor = hash.slice(1);
    try {
        return decodeURIComponent(anchor);
    } catch {
        return anchor;
    }
}

/**
 * The address of a page of the manual: a topic, or the list of a chapter's topics.
 * @param id The topic or the chapter.
 * @returns The address.
 */
export function topicPath(id: string): string {
    return `/help/${id}`;
}
