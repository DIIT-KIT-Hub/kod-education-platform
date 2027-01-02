import type { I18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import {
    Award,
    BriefcaseBusiness,
    BookOpenCheck,
    CalendarClock,
    CalendarX2,
    ClipboardCheck,
    ClipboardList,
    ClipboardPen,
    ClipboardX,
    FileCheck2,
    FileDown,
    FilePlus2,
    FileText,
    FileUp,
    FileX2,
    Forward,
    LifeBuoy,
    MessageSquareReply,
    MessageSquareText,
    MessagesSquare,
    Signature,
    Stamp,
    Undo2,
    UserCheck,
    UserX,
    type LucideIcon,
} from "lucide-react";
import type { NotificationDto, NotificationKind, TicketStatus } from "@/shared/api/schema";
import { ticketStatusNames } from "@/shared/i18n/display";
import { formatDay, kyivDay } from "@/shared/i18n/format";

/**
 * The icons of the notification kinds.
 */
export const notificationIcons: Record<NotificationKind, LucideIcon> = {
    NewsReply: MessageSquareReply,
    DocumentToSign: Signature,
    DocumentSigned: FileCheck2,
    DocumentRejected: FileX2,
    ChatMessage: MessagesSquare,
    TicketCreated: LifeBuoy,
    TicketReply: LifeBuoy,
    TicketStatusChanged: LifeBuoy,
    TicketAssigned: UserCheck,
    DocumentToApprove: Stamp,
    DocumentToAcknowledge: BookOpenCheck,
    DocumentForInformation: FileText,
    DocumentApproved: FileCheck2,
    DocumentAnnulled: FileX2,
    DocumentComment: MessageSquareText,
    DocumentDeadlineSoon: CalendarClock,
    DocumentOverdue: CalendarX2,
    DocumentOverdueForAuthor: CalendarX2,
    DocumentDeadlineMoved: CalendarClock,
    DocumentTaskDone: UserCheck,
    DocumentStepUnfilled: UserX,
    DocumentToAcquaint: BookOpenCheck,
    AcquaintanceOverdue: CalendarX2,
    ResolutionAssigned: ClipboardList,
    ResolutionReported: ClipboardPen,
    ResolutionReturned: ClipboardX,
    ResolutionDone: ClipboardCheck,
    ResolutionDueSoon: CalendarClock,
    ResolutionOverdue: CalendarX2,
    ResolutionOverdueForAuthor: CalendarX2,
    ResolutionDueMoved: CalendarClock,
    DocumentToSeal: Award,
    ContractExpiring: CalendarClock,
    ContractNoticeDeadline: CalendarClock,
    ContractExpired: CalendarX2,
    AppealAssigned: UserCheck,
    AppealDueSoon: CalendarClock,
    AppealOverdue: CalendarX2,
    AppealToReturn: Undo2,
    AppealFirstReview: Forward,
    AppealExtensionNotice: CalendarClock,
    AbsenceRecorded: CalendarClock,
    SubstituteAppointed: UserCheck,
    ExportReady: FileDown,
    ExportFailed: FileX2,
    ImportReady: FileUp,
    ImportFinished: FileCheck2,
    ImportFailed: FileX2,
    DealJoined: BriefcaseBusiness,
    DealDocumentAdded: FilePlus2,
    DealOfferMade: FileUp,
    DealOfferAccepted: FileCheck2,
    DealOfferDeclined: FileX2,
};

/**
 * The titles of the notification kinds (the chat, the comments and the state change build their own).
 */
const titles = {
    NewsReply: msg`Відповідь на Ваш коментар`,
    DocumentToSign: msg`Документ очікує Вашого підпису`,
    DocumentSigned: msg`Документ підписали всі підписанти`,
    DocumentRejected: msg`Документ відхилено`,
    TicketCreated: msg`Нове звернення до підтримки`,
    TicketReply: msg`Нова відповідь у зверненні до підтримки`,
    TicketAssigned: msg`Вам призначено звернення до підтримки`,
    DocumentToApprove: msg`Документ очікує Вашого погодження`,
    DocumentToAcknowledge: msg`Ознайомтеся з документом`,
    DocumentForInformation: msg`Документ надіслано Вам до відома`,
    DocumentApproved: msg`Документ погоджено`,
    DocumentAnnulled: msg`Документ анульовано`,
    DocumentOverdue: msg`Строк минув: документ чекає на Вас`,
    DocumentOverdueForAuthor: msg`Учасники прострочили Ваш документ`,
    DocumentTaskDone: msg`Завдання за документом уже виконано`,
    DocumentStepUnfilled: msg`Етап документа нікому виконати`,
    DocumentToAcquaint: msg`Вас просять ознайомитися з документом`,
    AcquaintanceOverdue: msg`Строк минув: Ви ще не ознайомилися з документом`,
    ResolutionAssigned: msg`Вам дали доручення`,
    ResolutionReported: msg`За Вашим дорученням є звіт`,
    ResolutionReturned: msg`Ваш звіт за дорученням повернуто`,
    ResolutionDone: msg`Доручення виконано`,
    ResolutionOverdue: msg`Ваше доручення прострочено`,
    ResolutionOverdueForAuthor: msg`Виконавці прострочили Ваше доручення`,
    DocumentToSeal: msg`Документ очікує на печатку організації`,
    AppealAssigned: msg`Вам призначено звернення громадянина`,
    AppealOverdue: msg`Строк минув: звернення громадянина без відповіді`,
    AbsenceRecorded: msg`Вам записали відсутність і призначили заступника`,
    SubstituteAppointed: msg`Вас призначено заступником`,
    ExportReady: msg`Файл експорту готовий`,
    ExportFailed: msg`Не вдалося підготувати файл експорту`,
    ImportReady: msg`Файл перевірено: перегляньте звіт імпорту`,
    ImportFinished: msg`Імпорт завершено`,
    ImportFailed: msg`Імпорт не вдався`,
    DealJoined: msg`Вас додано до угоди`,
    DealOfferAccepted: msg`Запропонований Вами файл прийнято`,
    DealOfferDeclined: msg`Запропонований Вами файл відхилено`,
} as const;

/**
 * The deadline a notification carries in its code.
 * @param code The code: the day (`yyyy-MM-dd`), of a resolution with the working days after it (`yyyy-MM-dd;3`).
 * @returns The day as people read it, or null when there is none.
 */
function deadlineOf(code: string | null): string | null {
    // Noon keeps the day the same in Kyiv.
    const day = code && /^(\d{4}-\d{2}-\d{2})(?:;\d+)?$/.exec(code)?.[1];
    return day ? formatDay(`${day}T12:00:00Z`) : null;
}

/**
 * Reads the working days to the last day of a resolution, or since it.
 * @param code The code (`yyyy-MM-dd;3`).
 * @returns The number, or null when there is none to tell.
 */
function workingDaysOf(code: string | null): string | null {
    const days = code && /^\d{4}-\d{2}-\d{2};(\d+)$/.exec(code)?.[1];
    return days && days !== "0" ? days : null;
}

/** What follows the day in the code of a contract's reminder whose person sees unsettled disagreements (the server's mark). */
const disagreementsMark = "+disagreements";

/**
 * The title of a reminder about a contract: with the disagreements the person knows of, when there are any.
 * @param notification The notification.
 * @param i18n The translator.
 * @returns The title.
 */
function contractTitle({ kind, code }: Pick<NotificationDto, "kind" | "code">, i18n: I18n): string {
    const disputed = code?.endsWith(disagreementsMark) === true;
    const day = deadlineOf(code?.replace(disagreementsMark, "") ?? null);
    if (kind === "ContractExpired") {
        return disputed ? i18n._(msg`Строк дії договору минув, а розбіжності не врегульовано`) : i18n._(msg`Строк дії договору минув`);
    }

    if (kind === "ContractNoticeDeadline") {
        if (!day) {
            return i18n._(msg`Договір продовжиться автоматично, якщо не повідомити про непродовження`);
        }

        // A reminder that came, or is read, after the last day asks for nothing that is too late.
        if ((code ?? "").slice(0, 10) < kyivDay(new Date())) {
            return disputed
                ? i18n._(msg`Строк повідомити про непродовження договору минув ${day}. Розбіжності не врегульовано`)
                : i18n._(msg`Строк повідомити про непродовження договору минув ${day}`);
        }

        return disputed
            ? i18n._(msg`Договір продовжиться автоматично, якщо не повідомити про непродовження до ${day}. Розбіжності не врегульовано`)
            : i18n._(msg`Договір продовжиться автоматично, якщо не повідомити про непродовження до ${day}`);
    }

    if (!day) {
        return i18n._(msg`Строк дії договору закінчується`);
    }

    return disputed ? i18n._(msg`Договір діє до ${day}, а розбіжності не врегульовано`) : i18n._(msg`Договір діє до ${day}`);
}

/**
 * Builds the title of a notification in the interface language.
 * @param notification The notification.
 * @param i18n The translator (`useLingui().i18n`).
 * @returns The title.
 */
export function notificationTitle(notification: NotificationDto, i18n: I18n): string {
    switch (notification.kind) {
        case "ChatMessage":
            return notification.count > 1 ? i18n._(msg`Нові повідомлення: ${notification.count}`) : i18n._(msg`Нове повідомлення`);
        case "DocumentComment":
            return notification.count > 1
                ? i18n._(msg`Нові коментарі до документа: ${notification.count}`)
                : i18n._(msg`Новий коментар до документа`);
        case "DealDocumentAdded":
            return notification.count > 1
                ? i18n._(msg`Нові документи в угоді: ${notification.count}`)
                : i18n._(msg`Новий документ в угоді`);
        case "DealOfferMade":
            return notification.count > 1
                ? i18n._(msg`Запропоновані файли чекають на рішення в угоді: ${notification.count}`)
                : i18n._(msg`Запропонований файл чекає на рішення в угоді`);
        case "DocumentDeadlineSoon": {
            const day = deadlineOf(notification.code);
            return day ? i18n._(msg`Документ чекає на Вас до ${day}`) : i18n._(msg`Наближається строк документа, який чекає на Вас`);
        }
        case "DocumentDeadlineMoved": {
            const day = deadlineOf(notification.code);
            return day ? i18n._(msg`Новий строк документа: до ${day}`) : i18n._(msg`Строк документа змінено`);
        }
        case "ResolutionDueSoon": {
            const day = deadlineOf(notification.code);
            const left = workingDaysOf(notification.code);
            if (day && left) {
                return i18n._(msg`Виконайте доручення до ${day}. Робочих днів до строку: ${left}`);
            }

            return day ? i18n._(msg`Виконайте доручення до ${day}`) : i18n._(msg`Наближається строк Вашого доручення`);
        }
        case "ResolutionOverdue": {
            const late = workingDaysOf(notification.code);
            return late ? i18n._(msg`Ваше доручення прострочено. Робочих днів після строку: ${late}`) : i18n._(titles.ResolutionOverdue);
        }
        case "ResolutionOverdueForAuthor": {
            const late = workingDaysOf(notification.code);
            return late
                ? i18n._(msg`Виконавці прострочили Ваше доручення. Робочих днів після строку: ${late}`)
                : i18n._(titles.ResolutionOverdueForAuthor);
        }
        case "ResolutionDueMoved": {
            const day = deadlineOf(notification.code);
            return day ? i18n._(msg`Новий строк доручення: до ${day}`) : i18n._(msg`Строк доручення змінено`);
        }
        case "ContractExpiring":
        case "ContractNoticeDeadline":
        case "ContractExpired":
            return contractTitle(notification, i18n);
        case "AppealDueSoon": {
            const day = deadlineOf(notification.code);
            return day
                ? i18n._(msg`Розгляньте звернення громадянина до ${day}`)
                : i18n._(msg`Наближається строк розгляду звернення громадянина`);
        }
        case "AppealToReturn": {
            const day = deadlineOf(notification.code);
            return day ? i18n._(msg`Поверніть звернення заявнику до ${day}`) : i18n._(msg`Поверніть звернення заявнику`);
        }
        case "AppealFirstReview": {
            const day = deadlineOf(notification.code);
            return day
                ? i18n._(msg`Перевірте до ${day}, чи не треба переслати звернення`)
                : i18n._(msg`Перевірте, чи не треба переслати звернення`);
        }
        case "AppealExtensionNotice": {
            const day = deadlineOf(notification.code);
            return day
                ? i18n._(msg`До ${day} дайте відповідь на запит або письмово повідомте про продовження`)
                : i18n._(msg`Дайте відповідь на запит або письмово повідомте про продовження`);
        }
        case "TicketStatusChanged": {
            // Own keys only: a code such as "constructor" must not pick up a member of Object.prototype.
            const code = notification.code;
            const status = code && Object.hasOwn(ticketStatusNames, code) ? ticketStatusNames[code as TicketStatus] : undefined;
            return status
                ? i18n._(msg`Статус звернення до підтримки: ${i18n._(status)}`)
                : i18n._(msg`Статус звернення до підтримки змінено`);
        }
        default:
            return i18n._(titles[notification.kind]);
    }
}
