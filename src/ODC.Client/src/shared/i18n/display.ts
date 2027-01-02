import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import type {
    AnnulmentReason,
    AppModule,
    AppealKind,
    AppealOutcome,
    AppealReturnReason,
    AppealSetAsideReason,
    AppealState,
    AppealWay,
    CaseFileState,
    CaseRetentionKind,
    CorrespondenceWay,
    CounterpartyKind,
    DealOfferState,
    DealRoomRole,
    DealRoomState,
    DestructionActState,
    DocumentFieldKind,
    DocumentFlow,
    DocumentLinkKind,
    DocumentStatus,
    ExternalInvitationState,
    IntegrityFailure,
    MaintenanceMode,
    MaintenanceOutcome,
    NotificationCategory,
    OrganizationCreationStep,
    OrganizationState,
    ParticipantRole,
    ReactionKind,
    RequestExtensionGround,
    ResolutionPart,
    ResolutionPartState,
    SignatureCheck,
    SignaturePackaging,
    SignerStatus,
    TicketCategory,
    TicketPriority,
    TicketStatus,
    UserStatusFilter,
} from "@/shared/api/schema";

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
    Tickets: msg`Звернення до підтримки`,
    Integrations: msg`Інтеграції`,
};

/**
 * The names of the states of a deal room.
 */
export const dealRoomStateNames: Record<DealRoomState, MessageDescriptor> = {
    Open: msg({ message: "Відкрита", context: "deal" }),
    Closed: msg({ message: "Закрита", context: "deal" }),
    Archived: msg({ message: "В архіві", context: "deal" }),
};

/**
 * What a person does in a deal room.
 */
export const dealRoomRoleNames: Record<DealRoomRole, MessageDescriptor> = {
    Member: msg({ message: "Учасник", context: "deal" }),
    Lead: msg({ message: "Ведучий", context: "deal" }),
};

/**
 * The names of the states of a file offered in a deal room.
 */
export const dealOfferStateNames: Record<DealOfferState, MessageDescriptor> = {
    Pending: msg({ message: "Чекає на рішення", context: "deal" }),
    Accepted: msg({ message: "Прийнято", context: "deal" }),
    Declined: msg({ message: "Відхилено", context: "deal" }),
};

/**
 * The names of the categories of notifications (the settings of the profile, the page of an unsubscribe link).
 */
export const notificationCategoryNames: Record<NotificationCategory, MessageDescriptor> = {
    DocumentsAction: msg`Документи, що чекають на Вас`,
    DocumentsProgress: msg`Перебіг Ваших документів`,
    Deals: msg`Угоди`,
    Chats: msg`Чати`,
    News: msg`Відповіді в новинах`,
    Requests: msg`Звернення до підтримки`,
    Exchange: msg`Файли та імпорт`,
};

/**
 * The number of a document in a line of text; one that waits for its registration has none.
 * @param number The registration number, or null.
 * @returns The descriptor: «№ 2026/000123», or «Проєкт».
 */
export function numberLabel(number: string | null): MessageDescriptor {
    return number ? msg`№ ${number}` : msg({ message: "Проєкт", context: "document-number" });
}

/**
 * The number of a document in a cell of its own.
 * @param number The registration number, or null.
 * @param translate Translates a name.
 * @returns The number itself, or «Проєкт».
 */
export function numberName(number: string | null, translate: (name: MessageDescriptor) => string): string {
    return number ?? translate(msg({ message: "Проєкт", context: "document-number" }));
}

/**
 * Where documents come from and go to: the kinds of registration journals.
 */
export const documentFlowNames: Record<DocumentFlow, MessageDescriptor> = {
    Incoming: msg({ message: "Вхідні", context: "document-flow" }),
    Outgoing: msg({ message: "Вихідні", context: "document-flow" }),
    Internal: msg({ message: "Внутрішні", context: "document-flow" }),
};

/**
 * How a document was received or sent.
 */
export const correspondenceWayNames: Record<CorrespondenceWay, MessageDescriptor> = {
    Email: msg({ message: "Електронна пошта", context: "correspondence-way" }),
    Post: msg({ message: "Пошта", context: "correspondence-way" }),
    Courier: msg({ message: "Кур'єр", context: "correspondence-way" }),
    InPerson: msg({ message: "Особисто", context: "correspondence-way" }),
    ElectronicSystem: msg({ message: "Система електронної взаємодії", context: "correspondence-way" }),
    Other: msg({ message: "Інший спосіб", context: "correspondence-way" }),
};

/**
 * The kinds of counterparties.
 */
export const counterpartyKindNames: Record<CounterpartyKind, MessageDescriptor> = {
    LegalEntity: msg({ message: "Юридична особа", context: "counterparty" }),
    Entrepreneur: msg({ message: "ФОП", context: "counterparty" }),
    Individual: msg({ message: "Фізична особа", context: "counterparty" }),
};

/**
 * The kinds of citizens' appeals.
 */
export const appealKindNames: Record<AppealKind, MessageDescriptor> = {
    Proposal: msg({ message: "Пропозиція", context: "appeal" }),
    Statement: msg({ message: "Заява", context: "appeal" }),
    Complaint: msg({ message: "Скарга", context: "appeal" }),
    InformationRequest: msg({ message: "Запит на інформацію", context: "appeal" }),
};

/**
 * How an appeal came.
 */
export const appealWayNames: Record<AppealWay, MessageDescriptor> = {
    InPerson: msg({ message: "Особисто", context: "appeal" }),
    Post: msg({ message: "Поштою", context: "appeal" }),
    Email: msg({ message: "Електронною поштою", context: "appeal" }),
    Phone: msg({ message: "Телефоном", context: "appeal" }),
    Electronic: msg({ message: "Через онлайн-сервіс", context: "appeal" }),
    Forwarded: msg({ message: "Від іншого органу", context: "appeal" }),
};

/**
 * The states of an appeal.
 */
export const appealStateNames: Record<AppealState, MessageDescriptor> = {
    Registered: msg({ message: "Зареєстровано", context: "appeal" }),
    InWork: msg({ message: "У роботі", context: "appeal" }),
    Extended: msg({ message: "Строк продовжено", context: "appeal" }),
    Redirected: msg({ message: "Переслано", context: "appeal" }),
    Answered: msg({ message: "Відповідь надано", context: "appeal" }),
    NotConsidered: msg({ message: "Не розглядається", context: "appeal" }),
    Returned: msg({ message: "Повернуто заявнику", context: "appeal" }),
    Closed: msg({ message: "Закрито", context: "appeal" }),
};

/**
 * How the work on an appeal ended.
 */
export const appealOutcomeNames: Record<AppealOutcome, MessageDescriptor> = {
    Satisfied: msg({ message: "Задоволено", context: "appeal" }),
    Explained: msg({ message: "Надано роз'яснення", context: "appeal" }),
    Refused: msg({ message: "Відмовлено", context: "appeal" }),
    Redirected: msg({ message: "Переслано за належністю", context: "appeal" }),
    Returned: msg({ message: "Повернуто для виправлення", context: "appeal" }),
    Other: msg({ message: "Інше", context: "appeal" }),
};

/**
 * Why an appeal is returned to the applicant.
 */
export const appealReturnReasonNames: Record<AppealReturnReason, MessageDescriptor> = {
    Improper: msg({ message: "Неправильно оформлене", context: "appeal" }),
    MissingData: msg({ message: "Бракує даних для рішення", context: "appeal" }),
};

/**
 * Why an appeal is not considered.
 */
export const appealSetAsideReasonNames: Record<AppealSetAsideReason, MessageDescriptor> = {
    Anonymous: msg({ message: "Звернення без підпису", context: "appeal" }),
    Repeated: msg({ message: "Повторне: на попереднє вже відповіли", context: "appeal" }),
    LateComplaint: msg({ message: "Скаргу подано із запізненням", context: "appeal" }),
};

/**
 * Why the answer to a request for information may be put off.
 */
export const requestExtensionGroundNames: Record<RequestExtensionGround, MessageDescriptor> = {
    LargeVolume: msg({ message: "Просять великий обсяг інформації", context: "appeal" }),
    SearchInManyData: msg({ message: "Інформацію треба шукати серед великої кількості даних", context: "appeal" }),
};

/**
 * The states of a case of the nomenclature.
 */
export const caseFileStateNames: Record<CaseFileState, MessageDescriptor> = {
    Open: msg({ message: "Відкрита", context: "case-file" }),
    Closed: msg({ message: "Закрита", context: "case-file" }),
    Transferred: msg({ message: "Передана до архіву", context: "case-file" }),
    Destroying: msg({ message: "Знищується", context: "case-file" }),
    Destroyed: msg({ message: "Знищена", context: "case-file" }),
};

/**
 * How long a case is kept.
 */
export const caseRetentionKindNames: Record<CaseRetentionKind, MessageDescriptor> = {
    Years: msg({ message: "Певну кількість років", context: "case-file" }),
    Permanent: msg({ message: "Постійно", context: "case-file" }),
    UntilNoLongerNeeded: msg({ message: "Доки не мине потреба", context: "case-file" }),
};

/**
 * The states of an act of destruction.
 */
export const destructionActStateNames: Record<DestructionActState, MessageDescriptor> = {
    Pending: msg({ message: "На погодженні", context: "destruction-act" }),
    Approved: msg({ message: "Погоджено", context: "destruction-act" }),
    Refused: msg({ message: "Відхилено", context: "destruction-act" }),
    Cancelled: msg({ message: "Скасовано", context: "destruction-act" }),
    Executing: msg({ message: "Виконується", context: "destruction-act" }),
    Executed: msg({ message: "Виконано", context: "destruction-act" }),
};

/**
 * What the check of the kept files found wrong.
 */
export const integrityFailureNames: Record<IntegrityFailure, MessageDescriptor> = {
    FileMissing: msg({ message: "Файл документа не вдалося прочитати", context: "integrity" }),
    FileChanged: msg({ message: "Файл документа змінено", context: "integrity" }),
    SignatureMissing: msg({ message: "Файл підпису не вдалося прочитати", context: "integrity" }),
    SignatureChanged: msg({ message: "Файл підпису змінено", context: "integrity" }),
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
    InProgress: msg`У роботі`,
    WaitingForAuthor: msg`Очікує відповіді автора`,
    Resolved: msg`Вирішено`,
    Closed: msg({ message: "Закрито", context: "ticket-status" }),
};

/**
 * The names of the kinds of a document type's own fields.
 */
export const documentFieldKindNames: Record<DocumentFieldKind, MessageDescriptor> = {
    Text: msg({ message: "Рядок тексту", context: "document-field" }),
    Multiline: msg({ message: "Кілька рядків тексту", context: "document-field" }),
    Number: msg({ message: "Число", context: "document-field" }),
    Date: msg({ message: "Дата", context: "document-field" }),
    Choice: msg({ message: "Вибір зі списку", context: "document-field" }),
    Flag: msg({ message: "Позначка «так» або «ні»", context: "document-field" }),
};

/**
 * How a link between two documents reads on the card of the document it was added to, and on the card of the other one.
 */
export const documentLinkNames: Record<DocumentLinkKind, { readonly outgoing: MessageDescriptor; readonly incoming: MessageDescriptor }> = {
    Related: {
        outgoing: msg({ message: "Пов'язаний з", context: "document-link" }),
        incoming: msg({ message: "Пов'язаний з", context: "document-link" }),
    },
    Replaces: {
        outgoing: msg({ message: "Замінює", context: "document-link" }),
        incoming: msg({ message: "Замінено документом", context: "document-link" }),
    },
    AnnexTo: {
        outgoing: msg({ message: "Додаток до", context: "document-link" }),
        incoming: msg({ message: "Має додаток", context: "document-link" }),
    },
    AnswerTo: {
        outgoing: msg({ message: "Відповідь на", context: "document-link" }),
        incoming: msg({ message: "Відповідь у документі", context: "document-link" }),
    },
    SupplementTo: {
        outgoing: msg({ message: "Додаткова угода до", context: "document-link" }),
        incoming: msg({ message: "Має додаткову угоду", context: "document-link" }),
    },
    ActTo: {
        outgoing: msg({ message: "Акт до", context: "document-link" }),
        incoming: msg({ message: "Має акт", context: "document-link" }),
    },
    DisagreementsTo: {
        outgoing: msg({ message: "Протокол розбіжностей до", context: "document-link" }),
        incoming: msg({ message: "Має протокол розбіжностей", context: "document-link" }),
    },
    SettlementTo: {
        outgoing: msg({ message: "Протокол узгодження розбіжностей до", context: "document-link" }),
        incoming: msg({ message: "Має протокол узгодження розбіжностей", context: "document-link" }),
    },
    Annuls: {
        outgoing: msg({ message: "Анулює документ", context: "document-link" }),
        incoming: msg({ message: "Анульовано актом", context: "document-link" }),
    },
};

/**
 * The names of document states.
 */
export const documentStatusNames: Record<DocumentStatus, MessageDescriptor> = {
    Draft: msg`Чернетка`,
    InSigning: msg`На розгляді`,
    Signed: msg`Підписано`,
    Rejected: msg`Відхилено`,
    Archived: msg`В архіві`,
    Approved: msg`Погоджено`,
    Annulled: msg({ message: "Анульовано", context: "document-status" }),
};

/**
 * What a participant of a route has done.
 */
export const participantDecisionNames: Record<Exclude<SignerStatus, "Pending">, MessageDescriptor> = {
    Signed: msg`Підписано`,
    Rejected: msg`Відмова`,
    Approved: msg`Погоджено`,
    Acknowledged: msg`Ознайомлено`,
    Informed: msg`Копію надіслано`,
    Superseded: msg`Виконано іншим учасником`,
};

/**
 * What a route asks of a participant.
 */
export const participantRoleNames: Record<ParticipantRole, MessageDescriptor> = {
    Sign: msg({ message: "Підписує", context: "participant-role" }),
    Approve: msg({ message: "Погоджує", context: "participant-role" }),
    Acknowledge: msg({ message: "Ознайомлюється", context: "participant-role" }),
    Inform: msg({ message: "Отримує копію", context: "participant-role" }),
    Seal: msg({ message: "Накладає печатку організації", context: "participant-role" }),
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
 * Where the invitation of a person without an account stands.
 */
export const invitationStateNames: Record<ExternalInvitationState, MessageDescriptor> = {
    Pending: msg({ message: "Запрошено", context: "invitation" }),
    Identified: msg({ message: "Особу підтверджено", context: "invitation" }),
    Signed: msg({ message: "Підписано", context: "invitation" }),
    Refused: msg({ message: "Відмовлено", context: "invitation" }),
    Revoked: msg({ message: "Відкликано", context: "invitation" }),
    Expired: msg({ message: "Строк минув", context: "invitation" }),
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
 * The names of what a maintenance of the cabinet closes.
 */
export const maintenanceModeNames: Record<MaintenanceMode, MessageDescriptor> = {
    ReadOnly: msg({ message: "Лише читання", context: "maintenance" }),
    Full: msg({ message: "Повне закриття", context: "maintenance" }),
};

/**
 * The names of how a maintenance of the cabinet ended.
 */
export const maintenanceOutcomeNames: Record<MaintenanceOutcome, MessageDescriptor> = {
    Completed: msg({ message: "Завершено", context: "maintenance" }),
    Cancelled: msg({ message: "Скасовано", context: "maintenance" }),
};

/**
 * The categories of the audit log filter (prefixes of the event codes). The events of the platform's ones are written only
 * in its own trail, which an organization's reader does not see.
 */
export const auditCategories: readonly { readonly prefix: string; readonly name: MessageDescriptor; readonly platform?: true }[] = [
    { prefix: "auth.", platform: true, name: msg`Автентифікація` },
    { prefix: "documents.", name: msg`Документи` },
    { prefix: "acquaintance.", name: msg`Ознайомлення працівників` },
    { prefix: "resolutions.", name: msg`Доручення` },
    { prefix: "registration.", name: msg`Журнали реєстрації` },
    { prefix: "contracts.", name: msg`Договори` },
    { prefix: "counterparties.", name: msg`Контрагенти` },
    { prefix: "casefiles.", name: msg`Справи` },
    { prefix: "appeals.", name: msg`Звернення громадян` },
    { prefix: "deals.", name: msg`Угоди` },
    { prefix: "users.", name: msg`Користувачі` },
    { prefix: "roles.", platform: true, name: msg`Ролі` },
    { prefix: "structure.", name: msg`Структура` },
    { prefix: "news.", platform: true, name: msg`Новини` },
    { prefix: "signing.", name: msg`Підписання файлів` },
    { prefix: "organizations.", platform: true, name: msg`Організації` },
    { prefix: "audit.", name: msg`Журнал аудиту` },
    { prefix: "outbox.", platform: true, name: msg`Черга подій` },
    { prefix: "email.", platform: true, name: msg`Черга листів` },
    { prefix: "storage.", platform: true, name: msg`Сховище файлів` },
    { prefix: "platform.", platform: true, name: msg`Платформа` },
    { prefix: "maintenance.", platform: true, name: msg`Обслуговування` },
    { prefix: "notifications.", platform: true, name: msg`Сповіщення` },
    { prefix: "exchange.", name: msg`Файли та імпорт` },
    { prefix: "data.", name: msg`Інші зміни даних` },
];

/**
 * The parts of people in a resolution.
 */
export const resolutionPartNames: Record<ResolutionPart, MessageDescriptor> = {
    Responsible: msg({ message: "Відповідальний(а)", context: "resolution-part" }),
    CoExecutor: msg({ message: "Співвиконавець(ця)", context: "resolution-part" }),
    ForInformation: msg({ message: "До відома", context: "resolution-part" }),
};

/**
 * Where the part of a person in a resolution stands.
 */
export const resolutionPartStateNames: Record<ResolutionPartState, MessageDescriptor> = {
    Pending: msg({ message: "Виконує", context: "resolution-part-state" }),
    Reported: msg({ message: "Відзвітовано", context: "resolution-part-state" }),
    Accepted: msg({ message: "Звіт прийнято", context: "resolution-part-state" }),
    Returned: msg({ message: "Звіт повернуто", context: "resolution-part-state" }),
};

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
    Structure: msg`Створення кореневого підрозділу`,
};

/**
 * The names of audit events by their codes (the server catalog is ODC.Platform.Shared.Domain.Audit.AuditActions); an unknown code is
 * shown as it is.
 */
export const auditActionNames: Readonly<Record<string, MessageDescriptor>> = {
    "auth.sign-in": msg({ message: "Вхід до кабінету", context: "audit" }),
    "auth.sign-in-failed": msg({ message: "Невдала спроба входу", context: "audit" }),
    "auth.locked-out": msg({ message: "Вхід заблоковано після невдалих спроб", context: "audit" }),
    "auth.sign-out": msg({ message: "Вихід із кабінету", context: "audit" }),
    "auth.authenticator-enrolled": msg({ message: "Автентифікатор підключено", context: "audit" }),
    "auth.authenticator-reset": msg({ message: "Автентифікатор скинуто", context: "audit" }),
    "auth.authenticator-code-sent": msg({ message: "Код для підключення автентифікатора надіслано", context: "audit" }),
    "auth.authenticator-replaced": msg({ message: "Автентифікатор замінено", context: "audit" }),
    "auth.step-up": msg({ message: "Дію підтверджено кодом або ключем доступу", context: "audit" }),
    "auth.recovery-codes": msg({ message: "Резервні коди створено наново", context: "audit" }),
    "auth.recovery-code-used": msg({ message: "Резервний код використано", context: "audit" }),
    "auth.passkey-added": msg({ message: "Ключ доступу додано", context: "audit" }),
    "auth.passkey-removed": msg({ message: "Ключ доступу видалено", context: "audit" }),
    "auth.password-changed": msg({ message: "Пароль змінено", context: "audit" }),
    "auth.password-reset": msg({ message: "Пароль скинуто", context: "audit" }),
    "auth.activation-code-sent": msg({ message: "Код активації надіслано", context: "audit" }),
    "auth.activation-failed": msg({ message: "Неправильний код активації", context: "audit" }),
    "auth.activation-locked": msg({ message: "Активацію заблоковано після неправильних кодів", context: "audit" }),
    "auth.account-activated": msg({ message: "Обліковий запис активовано", context: "audit" }),
    "auth.email-confirmation-sent": msg({ message: "Код підтвердження електронної пошти надіслано", context: "audit" }),
    "auth.email-confirmed": msg({ message: "Електронну пошту підтверджено", context: "audit" }),
    "auth.session-revoked": msg({ message: "Сеанси завершено", context: "audit" }),
    "auth.session-anomaly": msg({ message: "Підозріле використання сеансу", context: "audit" }),
    "auth.session-bound": msg({ message: "Сеанс прив'язано до пристрою", context: "audit" }),
    "auth.sso-linked": msg({ message: "Вхід через провайдера під'єднано", context: "audit" }),
    "auth.sso-unlinked": msg({ message: "Вхід через провайдера від'єднано", context: "audit" }),
    "auth.sso-provider-created": msg({ message: "Провайдера входу додано", context: "audit" }),
    "auth.sso-provider-updated": msg({ message: "Провайдера входу змінено", context: "audit" }),
    "auth.sso-provider-deleted": msg({ message: "Провайдера входу видалено", context: "audit" }),
    "auth.ldap-linked": msg({ message: "Вхід через каталог під'єднано", context: "audit" }),
    "auth.ldap-provider-created": msg({ message: "Каталог входу додано", context: "audit" }),
    "auth.ldap-provider-updated": msg({ message: "Каталог входу змінено", context: "audit" }),
    "auth.ldap-provider-deleted": msg({ message: "Каталог входу видалено", context: "audit" }),
    "auth.ldap-provider-checked": msg({ message: "З'єднання з каталогом перевірено", context: "audit" }),
    "auth.signing-key-replaced": msg({ message: "Ключ підпису токенів замінено", context: "audit" }),
    "users.created": msg({ message: "Користувача створено", context: "audit" }),
    "users.updated": msg({ message: "Користувача змінено", context: "audit" }),
    "users.status-changed": msg({ message: "Статус користувача змінено", context: "audit" }),
    "users.imported": msg({ message: "Користувачів імпортовано", context: "audit" }),
    "users.addresses-refused": msg({ message: "Адреси, зайняті іншими обліковими записами, відхилено", context: "audit" }),
    "users.administrator-granted": msg({ message: "Оператор призначив адміністратора платформи", context: "audit" }),
    "users.anonymized": msg({ message: "Обліковий запис знеособлено", context: "audit" }),
    "users.exported": msg({ message: "Користувачів експортовано", context: "audit" }),
    "users.photo-changed": msg({ message: "Фото профілю змінено", context: "audit" }),
    "roles.changed": msg({ message: "Роль змінено", context: "audit" }),
    "roles.deleted": msg({ message: "Роль видалено", context: "audit" }),
    "organizations.suspended": msg({ message: "Організацію призупинено", context: "audit" }),
    "organizations.resumed": msg({ message: "Роботу організації відновлено", context: "audit" }),
    "organizations.deletion-scheduled": msg({ message: "Видалення організації призначено", context: "audit" }),
    "organizations.deletion-cancelled": msg({ message: "Видалення організації скасовано", context: "audit" }),
    "organizations.deleted": msg({ message: "Організацію видалено", context: "audit" }),
    "organizations.passwords-rotated": msg({ message: "Паролі бази організації змінено", context: "audit" }),
    "organizations.creation-failed": msg({ message: "Організацію не створено", context: "audit" }),
    "organizations.trail-exported": msg({ message: "Журнал аудиту збережено перед видаленням бази", context: "audit" }),
    "organizations.archive-damaged": msg({ message: "Пошкоджений архів журналу відкладено при видаленні", context: "audit" }),
    "organizations.restored": msg({ message: "Організацію відновлено з резервної копії", context: "audit" }),
    "platform.restored": msg({ message: "Платформу відновлено з резервної копії", context: "audit" }),
    "organizations.backup-made": msg({ message: "Резервну копію організації створено", context: "audit" }),
    "organizations.backup-failed": msg({ message: "Резервну копію організації не створено", context: "audit" }),
    "organizations.backup-requested": msg({ message: "Резервну копію організації замовлено", context: "audit" }),
    "platform.backup-made": msg({ message: "Резервну копію платформи створено", context: "audit" }),
    "platform.backup-failed": msg({ message: "Резервну копію платформи не створено", context: "audit" }),
    "platform.backup-requested": msg({ message: "Резервну копію платформи замовлено", context: "audit" }),
    "maintenance.scheduled": msg({ message: "Обслуговування заплановано", context: "audit" }),
    "maintenance.changed": msg({ message: "Обслуговування змінено", context: "audit" }),
    "maintenance.started": msg({ message: "Обслуговування розпочато", context: "audit" }),
    "maintenance.ended": msg({ message: "Обслуговування завершено", context: "audit" }),
    "maintenance.cancelled": msg({ message: "Обслуговування скасовано", context: "audit" }),
    "maintenance.bypass-started": msg({ message: "Обхід обслуговування ввімкнено", context: "audit" }),
    "maintenance.bypass-ended": msg({ message: "Обхід обслуговування вимкнено", context: "audit" }),
    "structure.changed": msg({ message: "Структуру змінено", context: "audit" }),
    "structure.type-changed": msg({ message: "Тип підрозділу змінено", context: "audit" }),
    "structure.type-deleted": msg({ message: "Тип підрозділу видалено", context: "audit" }),
    "documents.created": msg({ message: "Документ створено", context: "audit" }),
    "documents.updated": msg({ message: "Документ змінено", context: "audit" }),
    "documents.submitted": msg({ message: "Документ надіслано на підпис", context: "audit" }),
    "documents.withdrawn": msg({ message: "Документ відкликано", context: "audit" }),
    "documents.signed": msg({ message: "Документ підписано", context: "audit" }),
    "documents.rejected": msg({ message: "Відмова в підписанні", context: "audit" }),
    "documents.approved": msg({ message: "Документ погоджено", context: "audit" }),
    "documents.approval-declined": msg({ message: "Відмова в погодженні", context: "audit" }),
    "documents.acknowledged": msg({ message: "Ознайомлення з документом підтверджено", context: "audit" }),
    "documents.sealed": msg({ message: "Печатку організації накладено", context: "audit" }),
    "documents.seal-declined": msg({ message: "Відмова накласти печатку організації", context: "audit" }),
    "documents.seal-uses-exported": msg({ message: "Журнал печатки експортовано", context: "audit" }),
    "organizations.code-changed": msg({ message: "Код ЄДРПОУ організації змінено", context: "audit" }),
    "documents.acquainted": msg({ message: "Працівник ознайомився з документом", context: "audit" }),
    "acquaintance.started": msg({ message: "Документ надіслано на ознайомлення", context: "audit" }),
    "acquaintance.recipients-added": msg({ message: "До ознайомлення додано працівників", context: "audit" }),
    "acquaintance.reminded": msg({ message: "Про ознайомлення нагадано", context: "audit" }),
    "acquaintance.closed": msg({ message: "Ознайомлення закрито", context: "audit" }),
    "acquaintance.exported": msg({ message: "Лист ознайомлення експортовано", context: "audit" }),
    "documents.archived": msg({ message: "Документ архівовано", context: "audit" }),
    "documents.restored": msg({ message: "Документ повернуто з архіву", context: "audit" }),
    "documents.annulment-started": msg({ message: "Анулювання документа розпочато", context: "audit" }),
    "documents.annulment-declined": msg({ message: "Анулювання документа не відбулося", context: "audit" }),
    "documents.annulled": msg({ message: "Документ анульовано за згодою сторін", context: "audit" }),
    "documents.deleted": msg({ message: "Документ видалено", context: "audit" }),
    "documents.route-created": msg({ message: "Збережений маршрут створено", context: "audit" }),
    "documents.route-updated": msg({ message: "Збережений маршрут змінено", context: "audit" }),
    "documents.route-deleted": msg({ message: "Збережений маршрут видалено", context: "audit" }),
    "documents.type-created": msg({ message: "Вид документа додано", context: "audit" }),
    "documents.type-updated": msg({ message: "Вид документа змінено", context: "audit" }),
    "documents.type-deleted": msg({ message: "Вид документа видалено", context: "audit" }),
    "documents.registered": msg({ message: "Документ зареєстровано", context: "audit" }),
    "documents.registration-changed": msg({ message: "Відомості реєстрації змінено", context: "audit" }),
    "registration.journal-created": msg({ message: "Журнал реєстрації додано", context: "audit" }),
    "registration.journal-updated": msg({ message: "Журнал реєстрації змінено", context: "audit" }),
    "registration.journal-deleted": msg({ message: "Журнал реєстрації видалено", context: "audit" }),
    "registration.book-exported": msg({ message: "Журнал реєстрації експортовано", context: "audit" }),
    "casefiles.created": msg({ message: "Справу додано до номенклатури", context: "audit" }),
    "casefiles.updated": msg({ message: "Справу змінено", context: "audit" }),
    "casefiles.rolled-over": msg({ message: "Номенклатуру перенесено на наступний рік", context: "audit" }),
    "casefiles.closed": msg({ message: "Справу закрито", context: "audit" }),
    "casefiles.document-filed": msg({ message: "Документ покладено до справи", context: "audit" }),
    "casefiles.archive-downloaded": msg({ message: "Архівний пакет справи завантажено", context: "audit" }),
    "casefiles.transferred": msg({ message: "Справу передано до архіву", context: "audit" }),
    "casefiles.hold-placed": msg({ message: "Знищення заборонено", context: "audit" }),
    "casefiles.hold-lifted": msg({ message: "Заборону на знищення знято", context: "audit" }),
    "casefiles.act-prepared": msg({ message: "Акт про знищення складено", context: "audit" }),
    "casefiles.act-approved": msg({ message: "Акт про знищення погоджено", context: "audit" }),
    "casefiles.act-refused": msg({ message: "Акт про знищення відхилено", context: "audit" }),
    "casefiles.act-cancelled": msg({ message: "Акт про знищення скасовано", context: "audit" }),
    "casefiles.destruction-started": msg({ message: "Знищення за актом розпочато", context: "audit" }),
    "casefiles.destroyed": msg({ message: "Справу знищено", context: "audit" }),
    "casefiles.act-executed": msg({ message: "Акт про знищення виконано", context: "audit" }),
    "casefiles.evidence-stamped": msg({ message: "Свідчення збереження створено", context: "audit" }),
    "casefiles.evidence-renewed": msg({ message: "Свідчення збереження поновлено", context: "audit" }),
    "casefiles.evidence-failed": msg({ message: "Позначку часу для справи не отримано", context: "audit" }),
    "casefiles.evidence-verified": msg({ message: "Свідчення збереження перевірено", context: "audit" }),
    "casefiles.copy-created": msg({ message: "Довгострокову копію підписаного файлу створено", context: "audit" }),
    "casefiles.copy-renewed": msg({ message: "Довгострокову копію продовжено", context: "audit" }),
    "casefiles.copy-failed": msg({ message: "Довгострокову копію не створено або не продовжено", context: "audit" }),
    "casefiles.copy-lapsed": msg({ message: "Строк довгострокової копії минув", context: "audit" }),
    "casefiles.copy-damaged": msg({ message: "Довгострокову копію пошкоджено", context: "audit" }),
    "documents.integrity-failed": msg({ message: "Перевірка виявила пошкоджений файл", context: "audit" }),
    "documents.integrity-acknowledged": msg({ message: "Пошкодження файлу взято до відома", context: "audit" }),
    "documents.pack-installed": msg({ message: "Набір видів документів додано", context: "audit" }),
    "contracts.terms-set": msg({ message: "Умови договору заповнено", context: "audit" }),
    "contracts.terms-changed": msg({ message: "Умови договору змінено", context: "audit" }),
    "contracts.disagreement-note-changed": msg({ message: "Нотатку про розбіжності до договору змінено", context: "audit" }),
    "contracts.terminated": msg({ message: "Договір позначено розірваним", context: "audit" }),
    "contracts.completed": msg({ message: "Договір позначено виконаним", context: "audit" }),
    "contracts.exported": msg({ message: "Реєстр договорів експортовано", context: "audit" }),
    "counterparties.created": msg({ message: "Контрагента додано", context: "audit" }),
    "counterparties.updated": msg({ message: "Контрагента змінено", context: "audit" }),
    "counterparties.deactivated": msg({ message: "Контрагента зроблено неактивним", context: "audit" }),
    "counterparties.activated": msg({ message: "Контрагента знову зроблено активним", context: "audit" }),
    "counterparties.deleted": msg({ message: "Контрагента видалено", context: "audit" }),
    "counterparties.imported": msg({ message: "Контрагентів імпортовано", context: "audit" }),
    "counterparties.exported": msg({ message: "Контрагентів експортовано", context: "audit" }),
    "documents.template-created": msg({ message: "Шаблон документа додано", context: "audit" }),
    "documents.template-updated": msg({ message: "Шаблон документа змінено", context: "audit" }),
    "documents.template-deleted": msg({ message: "Шаблон документа видалено", context: "audit" }),
    "documents.letterhead-created": msg({ message: "Бланк додано", context: "audit" }),
    "documents.letterhead-updated": msg({ message: "Бланк змінено", context: "audit" }),
    "documents.letterhead-deleted": msg({ message: "Бланк видалено", context: "audit" }),
    "documents.composed": msg({ message: "Файл документа сформовано", context: "audit" }),
    "documents.imported": msg({ message: "Підписаний документ імпортовано", context: "audit" }),
    "documents.import-refused": msg({ message: "Імпорт підписаних файлів відхилено", context: "audit" }),
    "documents.import-rechecked": msg({ message: "Підписи імпортованого документа перевірено знову", context: "audit" }),
    "documents.external-invited": msg({ message: "Зовнішнього підписанта запрошено", context: "audit" }),
    "documents.external-resent": msg({ message: "Зовнішньому підписанту надіслано новий код", context: "audit" }),
    "documents.external-revoked": msg({ message: "Запрошення зовнішнього підписанта відкликано", context: "audit" }),
    "documents.external-expired": msg({ message: "Строк запрошення зовнішнього підписанта минув", context: "audit" }),
    "documents.external-identified": msg({ message: "Зовнішній підписант підтвердив особу ключем", context: "audit" }),
    "documents.external-identification-failed": msg({
        message: "Ключ не відповідає запрошенню зовнішнього підписанта",
        context: "audit",
    }),
    "documents.external-locked": msg({ message: "Запрошення зовнішнього підписанта тимчасово заблоковано", context: "audit" }),
    "documents.external-opened": msg({ message: "Зовнішній підписант відкрив документ", context: "audit" }),
    "documents.external-signed": msg({ message: "Документ підписав зовнішній підписант", context: "audit" }),
    "documents.external-refused": msg({ message: "Зовнішній підписант відмовився підписати", context: "audit" }),
    "documents.linked": msg({ message: "Документи пов'язано", context: "audit" }),
    "documents.unlinked": msg({ message: "Зв'язок документів прибрано", context: "audit" }),
    "documents.annex-added": msg({ message: "Додаток до документа додано", context: "audit" }),
    "documents.annex-changed": msg({ message: "Додаток до документа змінено", context: "audit" }),
    "documents.annex-removed": msg({ message: "Додаток від документа прибрано", context: "audit" }),
    "documents.annexes-reordered": msg({ message: "Порядок додатків змінено", context: "audit" }),
    "documents.exported": msg({ message: "Реєстр документів експортовано", context: "audit" }),
    "documents.reindex-requested": msg({ message: "Переіндексацію документів розпочато", context: "audit" }),
    "documents.downloaded": msg({ message: "Файл документа відкрито або завантажено", context: "audit" }),
    "documents.comment-added": msg({ message: "Коментар до документа додано", context: "audit" }),
    "documents.comment-edited": msg({ message: "Коментар до документа змінено", context: "audit" }),
    "documents.comment-deleted": msg({ message: "Коментар до документа видалено", context: "audit" }),
    "documents.verification-code-created": msg({ message: "Код перевірки документа створено", context: "audit" }),
    "documents.verification-code-revoked": msg({ message: "Код перевірки документа відкликано", context: "audit" }),
    "documents.deadline-moved": msg({ message: "Строк документа змінено", context: "audit" }),
    "documents.reassigned": msg({ message: "Учасника маршруту замінено", context: "audit" }),
    "documents.absence-recorded": msg({ message: "Відсутність і заступника записано", context: "audit" }),
    "documents.absence-ended": msg({ message: "Відсутність завершено", context: "audit" }),
    "documents.signer-group-created": msg({ message: "Групу підписантів створено", context: "audit" }),
    "documents.signer-group-updated": msg({ message: "Групу підписантів змінено", context: "audit" }),
    "documents.signer-group-deleted": msg({ message: "Групу підписантів видалено", context: "audit" }),
    "resolutions.created": msg({ message: "Доручення створено", context: "audit" }),
    "resolutions.delegated": msg({ message: "Доручення передано далі", context: "audit" }),
    "resolutions.reported": msg({ message: "Звіт за дорученням надіслано", context: "audit" }),
    "resolutions.accepted": msg({ message: "Звіт за дорученням прийнято", context: "audit" }),
    "resolutions.returned": msg({ message: "Звіт за дорученням повернуто", context: "audit" }),
    "resolutions.cancelled": msg({ message: "Доручення скасовано", context: "audit" }),
    "resolutions.due-moved": msg({ message: "Строк доручення змінено", context: "audit" }),
    "resolutions.control-changed": msg({ message: "Контроль доручення змінено", context: "audit" }),
    "resolutions.assignees-changed": msg({ message: "Виконавців доручення змінено", context: "audit" }),
    "resolutions.drafted": msg({ message: "Чернетку доручення збережено", context: "audit" }),
    "documents.resolution-signed": msg({ message: "Доручення підписано", context: "audit" }),
    "resolutions.signature-downloaded": msg({ message: "Файл підпису доручення завантажено", context: "audit" }),
    "resolutions.exported": msg({ message: "Список доручень експортовано", context: "audit" }),
    "appeals.registered": msg({ message: "Звернення громадянина зареєстровано", context: "audit" }),
    "appeals.assigned": msg({ message: "Виконавця звернення громадянина призначено", context: "audit" }),
    "appeals.extended": msg({ message: "Строк звернення громадянина продовжено", context: "audit" }),
    "appeals.shortened": msg({ message: "Строк звернення громадянина скорочено", context: "audit" }),
    "appeals.return-planned": msg({ message: "Позначку про повернення звернення громадянина змінено", context: "audit" }),
    "appeals.returned": msg({ message: "Звернення громадянина повернуто заявнику", context: "audit" }),
    "appeals.set-aside": msg({ message: "Звернення громадянина залишено без розгляду", context: "audit" }),
    "appeals.redirected": msg({ message: "Звернення громадянина переслано за належністю", context: "audit" }),
    "appeals.answer-linked": msg({ message: "Документ-відповідь додано до звернення громадянина", context: "audit" }),
    "appeals.answer-unlinked": msg({ message: "Документ-відповідь прибрано зі звернення громадянина", context: "audit" }),
    "appeals.answered": msg({ message: "Відповідь на звернення громадянина підписано", context: "audit" }),
    "appeals.closed": msg({ message: "Звернення громадянина закрито", context: "audit" }),
    "appeals.reopened": msg({ message: "Звернення громадянина повернуто до роботи", context: "audit" }),
    "appeals.file-linked": msg({ message: "Документ додано до звернення громадянина", context: "audit" }),
    "appeals.file-unlinked": msg({ message: "Документ прибрано зі звернення громадянина", context: "audit" }),
    "appeals.applicant-erased": msg({ message: "Персональні дані заявника видалено", context: "audit" }),
    "appeals.report-exported": msg({ message: "Звіт про звернення громадян експортовано", context: "audit" }),
    "appeals.topic-created": msg({ message: "Тему звернень створено", context: "audit" }),
    "appeals.topic-updated": msg({ message: "Тему звернень змінено", context: "audit" }),
    "appeals.topic-deleted": msg({ message: "Тему звернень видалено", context: "audit" }),
    "appeals.non-working-day-created": msg({ message: "Неробочий день додано", context: "audit" }),
    "appeals.non-working-day-updated": msg({ message: "Неробочий день змінено", context: "audit" }),
    "appeals.non-working-day-deleted": msg({ message: "Неробочий день видалено", context: "audit" }),
    "deals.room-created": msg({ message: "Угоду створено", context: "audit" }),
    "deals.room-updated": msg({ message: "Угоду змінено", context: "audit" }),
    "deals.room-closed": msg({ message: "Угоду закрито", context: "audit" }),
    "deals.room-reopened": msg({ message: "Угоду відкрито знову", context: "audit" }),
    "deals.room-archived": msg({ message: "Угоду переміщено до архіву", context: "audit" }),
    "deals.member-added": msg({ message: "Учасників додано до угоди", context: "audit" }),
    "deals.member-removed": msg({ message: "Учасник більше не бере участі в угоді", context: "audit" }),
    "deals.document-added": msg({ message: "Документ додано до угоди", context: "audit" }),
    "deals.document-removed": msg({ message: "Документ прибрано з угоди", context: "audit" }),
    "deals.offer-made": msg({ message: "В угоді запропоновано файл", context: "audit" }),
    "deals.offer-accepted": msg({ message: "Запропонований файл прийнято", context: "audit" }),
    "deals.offer-declined": msg({ message: "Запропонований файл відхилено", context: "audit" }),
    "deals.offer-expired": msg({ message: "Строк запропонованого файлу минув", context: "audit" }),
    "deals.timeline-exported": msg({ message: "Хронологію угоди вивантажено", context: "audit" }),
    "news.changed": msg({ message: "Новину збережено", context: "audit" }),
    "news.deleted": msg({ message: "Новину видалено", context: "audit" }),
    "news.comment-deleted": msg({ message: "Коментар видалено", context: "audit" }),
    "signing.files-signed": msg({ message: "Файли підписано", context: "audit" }),
    "signing.signed-file-deleted": msg({ message: "Підписаний файл видалено", context: "audit" }),
    "signing.signed-file-expired": msg({ message: "Підписаний файл видалено після виходу з організації", context: "audit" }),
    "signing.trust-list-approved": msg({ message: "Довірчий список схвалено", context: "audit" }),
    "signing.tax-number-confirmed": msg({ message: "РНОКПП підтверджено підписом", context: "audit" }),
    "signing.tax-number-taken": msg({ message: "Відмова: РНОКПП уже підтверджено в іншому обліковому записі", context: "audit" }),
    "signing.tax-number-evidence-read": msg({ message: "Підписані заяви про РНОКПП переглянуто", context: "audit" }),
    "audit.archived": msg({ message: "Журнал аудиту архівовано", context: "audit" }),
    "audit.viewed": msg({ message: "Журнал аудиту переглянуто", context: "audit" }),
    "audit.chain-key-created": msg({ message: "Ключ ланцюжків журналу аудиту створено", context: "audit" }),
    "audit.chain-broken": msg({ message: "Ланцюжок журналу аудиту порушено", context: "audit" }),
    "audit.chain-verified": msg({ message: "Ланцюжок журналу аудиту перевірено: цілий", context: "audit" }),
    "audit.chain-accepted": msg({ message: "Журнал аудиту прийнято після порушення", context: "audit" }),
    "outbox.retried": msg({ message: "Подію повернуто в чергу", context: "audit" }),
    "outbox.discarded": msg({ message: "Подію вилучено з черги", context: "audit" }),
    "email.retried": msg({ message: "Лист повернуто в чергу", context: "audit" }),
    "email.resumed": msg({ message: "Надсилання листів із черги відновлено", context: "audit" }),
    "email.discarded": msg({ message: "Лист вилучено з черги", context: "audit" }),
    "storage.platform-key-created": msg({ message: "Ключ файлів платформи створено", context: "audit" }),
    "storage.platform-key-lost": msg({ message: "Ключ файлів платформи визнано втраченим", context: "audit" }),
    "storage.file-key-added": msg({ message: "Ключ файлів додано", context: "audit" }),
    "storage.file-key-retired": msg({ message: "Попередній ключ файлів вилучено", context: "audit" }),
    "storage.malware-refused": msg({ message: "Файл зі шкідливим кодом відхилено", context: "audit" }),
    "storage.upload-not-scanned": msg({ message: "Файл збережено без перевірки на шкідливий код", context: "audit" }),
    "notifications.settings-changed": msg({ message: "Налаштування сповіщень змінено", context: "audit" }),
    "notifications.unsubscribed": msg({ message: "Листи про сповіщення вимкнено за посиланням", context: "audit" }),
    "notifications.push-key-created": msg({ message: "Ключ сповіщень у браузері створено", context: "audit" }),
    "notifications.push-subscribed": msg({ message: "Сповіщення в браузері увімкнено", context: "audit" }),
    "notifications.push-unsubscribed": msg({ message: "Сповіщення в браузері вимкнено", context: "audit" }),
    "notifications.telegram-linked": msg({ message: "Telegram підключено", context: "audit" }),
    "notifications.telegram-unlinked": msg({ message: "Telegram відключено", context: "audit" }),
    "integrations.api-key-created": msg({ message: "Ключ API створено", context: "audit" }),
    "integrations.api-key-revoked": msg({ message: "Ключ API відкликано", context: "audit" }),
    "integrations.api-key-expired": msg({ message: "Строк дії ключа API минув", context: "audit" }),
    "exchange.export-ordered": msg({ message: "Замовлено експорт", context: "audit" }),
    "exchange.import-ordered": msg({ message: "Передано файл для імпорту", context: "audit" }),
    "exchange.import-confirmed": msg({ message: "Імпорт підтверджено", context: "audit" }),
    "exchange.job-cancelled": msg({ message: "Імпорт або експорт скасовано", context: "audit" }),
    "exchange.file-prepared": msg({ message: "Файл експорту підготовлено", context: "audit" }),
    "exchange.file-downloaded": msg({ message: "Файл експорту завантажено", context: "audit" }),
    "integrations.mcp-called": msg({ message: "Програма читала дані через MCP", context: "audit" }),
    "integrations.webhook-created": msg({ message: "Вебхук створено", context: "audit" }),
    "integrations.webhook-updated": msg({ message: "Вебхук змінено", context: "audit" }),
    "integrations.webhook-deleted": msg({ message: "Вебхук видалено", context: "audit" }),
    "integrations.webhook-secret-rotated": msg({ message: "Секрет вебхука змінено", context: "audit" }),
    "integrations.webhook-redelivered": msg({ message: "Подію вебхука надіслано ще раз", context: "audit" }),
    "integrations.webhook-tested": msg({ message: "Вебхук перевірено", context: "audit" }),
    "integrations.webhook-disabled": msg({ message: "Вебхук вимкнено кабінетом", context: "audit" }),
    "integrations.scim-connection-created": msg({ message: "З'єднання SCIM створено", context: "audit" }),
    "integrations.scim-connection-renewed": msg({ message: "Токен з'єднання SCIM замінено", context: "audit" }),
    "integrations.scim-connection-revoked": msg({ message: "З'єднання SCIM відкликано", context: "audit" }),
    "integrations.scim-user-created": msg({ message: "Система організації створила користувача", context: "audit" }),
    "integrations.scim-user-updated": msg({ message: "Система організації змінила користувача", context: "audit" }),
    "integrations.scim-user-blocked": msg({ message: "Система організації заблокувала користувача", context: "audit" }),
    "integrations.scim-user-unblocked": msg({ message: "Система організації розблокувала користувача", context: "audit" }),
    "integrations.scim-user-removed": msg({ message: "Система організації прибрала користувача", context: "audit" }),
    "data.changed": msg({ message: "Дані змінено", context: "audit" }),
};
