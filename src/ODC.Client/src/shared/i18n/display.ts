import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import type {
    AnnulmentReason,
    AppModule,
    DocumentKind,
    DocumentStatus,
    NewsCategory,
    OrganizationCreationStep,
    OrganizationState,
    ReactionKind,
    SignatureCheck,
    SignaturePackaging,
    SignerStatus,
    SigningMode,
    TicketCategory,
    TicketPriority,
    TicketStatus,
    UserStatusFilter,
} from "@/shared/api/schema";

/**
 * The names of document kinds (the context separates "Довідка" = Certificate from "Довідка" = Help).
 */
export const documentKindNames: Record<DocumentKind, MessageDescriptor> = {
    Order: msg({ message: "Наказ", context: "document-kind" }),
    Directive: msg({ message: "Розпорядження", context: "document-kind" }),
    Memo: msg({ message: "Службова записка", context: "document-kind" }),
    Application: msg({ message: "Заява", context: "document-kind" }),
    Report: msg({ message: "Звіт", context: "document-kind" }),
    Minutes: msg({ message: "Протокол", context: "document-kind" }),
    Contract: msg({ message: "Договір", context: "document-kind" }),
    Certificate: msg({ message: "Довідка", context: "document-kind" }),
    Regulation: msg({ message: "Положення / інструкція", context: "document-kind" }),
    Letter: msg({ message: "Лист", context: "document-kind" }),
    Act: msg({ message: "Акт", context: "document-kind" }),
    Other: msg({ message: "Інший документ", context: "document-kind" }),
};

/**
 * The names of the modules (groups of permissions).
 */
export const moduleNames: Record<AppModule, MessageDescriptor> = {
    Documents: msg`Документообіг`,
    Signing: msg`Електронний підпис`,
    News: msg`Новини`,
    Structure: msg`Структура`,
    Users: msg`Користувачі`,
    Administration: msg`Адміністрування`,
    Audit: msg`Аудит`,
    Chats: msg`Чати`,
    Tickets: msg`Звернення`,
};

/**
 * The names of request categories.
 */
export const ticketCategoryNames: Record<TicketCategory, MessageDescriptor> = {
    Bug: msg({ message: "Помилка", context: "ticket-category" }),
    Suggestion: msg`Пропозиція`,
    Question: msg`Запитання`,
    Access: msg`Доступ і права`,
    Other: msg({ message: "Інше", context: "ticket-category" }),
};

/**
 * The names of request priorities.
 */
export const ticketPriorityNames: Record<TicketPriority, MessageDescriptor> = {
    Low: msg`Низький`,
    Normal: msg`Звичайний`,
    High: msg`Високий`,
    Critical: msg`Критичний`,
};

/**
 * The names of request states.
 */
export const ticketStatusNames: Record<TicketStatus, MessageDescriptor> = {
    New: msg({ message: "Нове", context: "ticket-status" }),
    InProgress: msg`В роботі`,
    WaitingForAuthor: msg`Очікує відповіді автора`,
    Resolved: msg`Вирішено`,
    Closed: msg({ message: "Закрито", context: "ticket-status" }),
};

/**
 * The names of document states.
 */
export const documentStatusNames: Record<DocumentStatus, MessageDescriptor> = {
    Draft: msg`Чернетка`,
    InSigning: msg`На підписанні`,
    Signed: msg`Підписано`,
    Rejected: msg`Відхилено`,
    Archived: msg`В архіві`,
};

/**
 * The names of news categories.
 */
export const newsCategoryNames: Record<NewsCategory, MessageDescriptor> = {
    News: msg`Новини`,
    Announcement: msg`Оголошення`,
    Event: msg`Подія`,
    Training: msg`Навчання та розвиток`,
    Projects: msg`Проєкти та досягнення`,
};

/**
 * The states of a signer on a route.
 */
export const signerStatusNames: Record<SignerStatus, MessageDescriptor> = {
    Pending: msg`Очікується підпис`,
    Signed: msg`Підписав(-ла)`,
    Rejected: msg`Відмовив(-ла)`,
};

/**
 * The orders of signing.
 */
export const signingModeNames: Record<SigningMode, MessageDescriptor> = {
    Sequential: msg`Послідовно`,
    Parallel: msg`Паралельно`,
};

/**
 * The packagings of a signature.
 */
export const packagingNames: Record<SignaturePackaging, MessageDescriptor> = {
    Detached: msg`окремо від даних (зовнішній)`,
    Enveloped: msg`з даними (внутрішній)`,
};

/**
 * Why a signature of a document no longer counts.
 */
export const annulmentReasonNames: Record<AnnulmentReason, MessageDescriptor> = {
    FileReplaced: msg`файл документа замінено`,
    RouteChanged: msg`підписанта прибрано з маршруту`,
    FormatChanged: msg`автор обрав інший формат підпису`,
};

/**
 * Who verified a signature when the cabinet received it.
 */
export const signatureCheckNames: Record<SignatureCheck, MessageDescriptor> = {
    Server: msg`Перевірено сервером: підпис, документ і кваліфікований сертифікат`,
    Library: msg`Не перевірено сервером: прийнято без криптографічної перевірки`,
};

/**
 * The reactions in the order of the picker: their names (for assistive technology and tooltips) and emojis.
 */
export const reactions: readonly { readonly kind: ReactionKind; readonly name: MessageDescriptor; readonly emoji: string }[] = [
    { kind: "Like", name: msg`Подобається`, emoji: "👍" },
    { kind: "Dislike", name: msg`Не подобається`, emoji: "👎" },
    { kind: "Love", name: msg`Любов`, emoji: "❤️" },
    { kind: "Clap", name: msg`Оплески`, emoji: "👏" },
    { kind: "Celebrate", name: msg`Вітаю`, emoji: "🎉" },
    { kind: "Laugh", name: msg`Смішно`, emoji: "😄" },
    { kind: "Wow", name: msg`Вражає`, emoji: "😮" },
    { kind: "Thinking", name: msg`Сумнівно`, emoji: "🤔" },
    { kind: "Sad", name: msg`Сумно`, emoji: "😢" },
    { kind: "Angry", name: msg`Обурює`, emoji: "😡" },
];

/**
 * The account states of the user filter.
 */
export const userStatusNames: Record<UserStatusFilter, MessageDescriptor> = {
    All: msg`Усі статуси`,
    Active: msg`Активні`,
    Blocked: msg`Заблоковані`,
    AwaitingActivation: msg`Очікують активації`,
};

/**
 * The categories of the audit log filter (prefixes of the event codes).
 */
export const auditCategories: readonly { readonly prefix: string; readonly name: MessageDescriptor }[] = [
    { prefix: "auth.", name: msg`Автентифікація` },
    { prefix: "documents.", name: msg`Документи` },
    { prefix: "users.", name: msg`Користувачі` },
    { prefix: "roles.", name: msg`Ролі` },
    { prefix: "structure.", name: msg`Структура` },
    { prefix: "news.", name: msg`Новини` },
    { prefix: "signing.", name: msg`Підписання файлів` },
    { prefix: "organizations.", name: msg`Організації` },
    { prefix: "audit.", name: msg`Журнал аудиту` },
    { prefix: "outbox.", name: msg`Черга подій` },
    { prefix: "email.", name: msg`Черга листів` },
    { prefix: "storage.", name: msg`Сховище файлів` },
    { prefix: "data.", name: msg`Інші зміни даних` },
];

/**
 * The states of an organization.
 */
export const organizationStateNames: Record<OrganizationState, MessageDescriptor> = {
    Creating: msg({ message: "Створюється", context: "organization-state" }),
    Active: msg({ message: "Працює", context: "organization-state" }),
    Suspended: msg({ message: "Призупинена", context: "organization-state" }),
    Deleting: msg({ message: "Видаляється", context: "organization-state" }),
};

/**
 * The steps of the creation of an organization, which runs in the background.
 */
export const organizationCreationStepNames: Record<OrganizationCreationStep, MessageDescriptor> = {
    Queued: msg`У черзі на створення`,
    Database: msg`Створення бази даних і її ролей`,
    Schema: msg`Створення таблиць бази`,
    Structure: msg`Запис кореневого підрозділу`,
};

/**
 * The names of audit events by their codes (the server catalog is ODC.Platform.Shared.Domain.Audit.AuditActions); an unknown code is
 * shown as it is.
 */
export const auditActionNames: Readonly<Record<string, MessageDescriptor>> = {
    "auth.sign-in": msg({ message: "Вхід у систему", context: "audit" }),
    "auth.sign-in-failed": msg({ message: "Невдала спроба входу", context: "audit" }),
    "auth.locked-out": msg({ message: "Блокування після спроб входу", context: "audit" }),
    "auth.sign-out": msg({ message: "Вихід із системи", context: "audit" }),
    "auth.authenticator-enrolled": msg({ message: "Підключено автентифікатор", context: "audit" }),
    "auth.authenticator-reset": msg({ message: "Скинуто автентифікатор", context: "audit" }),
    "auth.recovery-codes": msg({ message: "Нові резервні коди", context: "audit" }),
    "auth.password-changed": msg({ message: "Зміна пароля", context: "audit" }),
    "auth.password-reset": msg({ message: "Скидання пароля", context: "audit" }),
    "auth.activation-code-sent": msg({ message: "Надіслано код активації", context: "audit" }),
    "auth.activation-failed": msg({ message: "Неправильний код активації", context: "audit" }),
    "auth.activation-locked": msg({ message: "Активацію заблоковано після невдалих кодів", context: "audit" }),
    "auth.account-activated": msg({ message: "Активація облікового запису", context: "audit" }),
    "auth.email-confirmation-sent": msg({ message: "Надіслано код підтвердження адреси", context: "audit" }),
    "auth.email-confirmed": msg({ message: "Підтвердження адреси", context: "audit" }),
    "auth.session-revoked": msg({ message: "Завершення сесій", context: "audit" }),
    "users.created": msg({ message: "Створено користувача", context: "audit" }),
    "users.updated": msg({ message: "Змінено користувача", context: "audit" }),
    "users.status-changed": msg({ message: "Зміна статусу користувача", context: "audit" }),
    "users.imported": msg({ message: "Імпорт користувачів", context: "audit" }),
    "users.exported": msg({ message: "Експорт користувачів", context: "audit" }),
    "users.photo-changed": msg({ message: "Нове фото профілю", context: "audit" }),
    "roles.changed": msg({ message: "Зміна ролі", context: "audit" }),
    "roles.deleted": msg({ message: "Видалення ролі", context: "audit" }),
    "organizations.suspended": msg({ message: "Призупинення організації", context: "audit" }),
    "organizations.resumed": msg({ message: "Відновлення організації", context: "audit" }),
    "organizations.deleted": msg({ message: "Видалення організації", context: "audit" }),
    "organizations.passwords-rotated": msg({ message: "Нові паролі бази організації", context: "audit" }),
    "organizations.creation-failed": msg({ message: "Невдале створення організації", context: "audit" }),
    "organizations.trail-exported": msg({ message: "Журнал аудиту збережено перед видаленням бази", context: "audit" }),
    "organizations.archive-damaged": msg({ message: "Пошкоджений архів журналу відкладено при видаленні", context: "audit" }),
    "structure.changed": msg({ message: "Зміна структури", context: "audit" }),
    "structure.type-changed": msg({ message: "Зміна типу підрозділу", context: "audit" }),
    "structure.type-deleted": msg({ message: "Видалення типу підрозділу", context: "audit" }),
    "documents.created": msg({ message: "Створено документ", context: "audit" }),
    "documents.updated": msg({ message: "Документ змінено", context: "audit" }),
    "documents.submitted": msg({ message: "Документ на підписання", context: "audit" }),
    "documents.withdrawn": msg({ message: "Документ відкликано", context: "audit" }),
    "documents.signed": msg({ message: "Документ підписано", context: "audit" }),
    "documents.rejected": msg({ message: "Відмова в підписанні", context: "audit" }),
    "documents.archived": msg({ message: "Документ в архіві", context: "audit" }),
    "documents.deleted": msg({ message: "Документ видалено", context: "audit" }),
    "news.changed": msg({ message: "Зміна новини", context: "audit" }),
    "news.deleted": msg({ message: "Видалення новини", context: "audit" }),
    "news.comment-deleted": msg({ message: "Видалення коментаря", context: "audit" }),
    "signing.files-signed": msg({ message: "Підписано файли", context: "audit" }),
    "signing.signed-file-deleted": msg({ message: "Видалення підписаного файлу", context: "audit" }),
    "signing.signed-file-expired": msg({ message: "Видалення підписаного файлу після виходу з організації", context: "audit" }),
    "signing.trust-list-approved": msg({ message: "Підтверджено список довіри", context: "audit" }),
    "signing.tax-number-confirmed": msg({ message: "Підтвердження РНОКПП підписом", context: "audit" }),
    "signing.tax-number-taken": msg({ message: "Відмова: РНОКПП уже підтверджено в іншому обліковому записі", context: "audit" }),
    "signing.tax-number-evidence-read": msg({ message: "Перегляд підписаних заяв про РНОКПП", context: "audit" }),
    "audit.archived": msg({ message: "Архівування журналу аудиту", context: "audit" }),
    "outbox.retried": msg({ message: "Повторна доставка події з черги", context: "audit" }),
    "outbox.discarded": msg({ message: "Подію вилучено з черги", context: "audit" }),
    "email.retried": msg({ message: "Повторне надсилання листа з черги", context: "audit" }),
    "email.resumed": msg({ message: "Відновлено надсилання листів, що чекали в черзі", context: "audit" }),
    "email.discarded": msg({ message: "Лист вилучено з черги", context: "audit" }),
    "storage.platform-key-created": msg({ message: "Створено ключ файлів платформи", context: "audit" }),
    "storage.platform-key-lost": msg({ message: "Ключ файлів платформи визнано втраченим", context: "audit" }),
    "data.changed": msg({ message: "Зміна даних", context: "audit" }),
};
