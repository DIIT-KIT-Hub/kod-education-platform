import { describe, expect, it } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import type { NotificationDto } from "@/shared/api/schema";
import { notificationTitle } from "./display";

/**
 * A reminder about a contract.
 * @param kind Its kind.
 * @param code The machine value: the day, with a mark for whoever sees unsettled disagreements.
 * @returns The notification.
 */
function reminder(kind: NotificationDto["kind"], code: string | null): NotificationDto {
    return {
        id: "n-1",
        kind,
        actor: null,
        entityId: "doc-1",
        subject: "Договір постачання",
        preview: null,
        code,
        link: "/documents/doc-1",
        count: 1,
        createdAt: "2026-11-09T08:00:00Z",
        readAt: null,
        organizationId: "00000000-0000-7000-8000-0000000000f1",
        organizationCode: "ORG",
    };
}

describe("the title of a reminder about a contract", () => {
    it.each(["ContractExpiring", "ContractNoticeDeadline", "ContractExpired"] as const)("names unsettled disagreements: %s", (kind) => {
        const plain = notificationTitle(reminder(kind, "2027-12-31"), i18n);
        const disputed = notificationTitle(reminder(kind, "2027-12-31+disagreements"), i18n);

        expect(plain.toLowerCase()).not.toContain("розбіжності");
        expect(disputed.toLowerCase()).toContain("розбіжності не врегульовано");
        expect(disputed).not.toContain("+");
    });

    it("does not ask for a notice once the last day has passed (R9-F05)", () => {
        const past = notificationTitle(reminder("ContractNoticeDeadline", "2020-01-31"), i18n);
        const disputed = notificationTitle(reminder("ContractNoticeDeadline", "2020-01-31+disagreements"), i18n);

        expect(past).toMatch(/^Строк повідомити про непродовження договору минув 31/);
        expect(disputed).toMatch(/минув 31.*Розбіжності не врегульовано$/);
        expect(notificationTitle(reminder("ContractNoticeDeadline", "2999-01-31"), i18n)).not.toContain("минув");
    });

    it("does without a day", () => {
        expect(notificationTitle(reminder("ContractExpiring", null), i18n)).toBe("Строк дії договору закінчується");
    });
});

describe("the title of a notification about an absence", () => {
    it.each([
        ["AbsenceRecorded", "Вам записали відсутність і призначили заступника"],
        ["SubstituteAppointed", "Вас призначено заступником"],
    ] as const)("says what was recorded: %s", (kind, title) => {
        expect(notificationTitle(reminder(kind, null), i18n)).toBe(title);
    });
});

describe("the title of a notification about a file or an import", () => {
    it.each([
        ["ExportReady", "Файл експорту готовий"],
        ["ExportFailed", "Не вдалося підготувати файл експорту"],
        ["ImportReady", "Файл перевірено: перегляньте звіт імпорту"],
        ["ImportFinished", "Імпорт завершено"],
        ["ImportFailed", "Імпорт не вдався"],
    ] as const)("says what happened: %s", (kind, title) => {
        expect(notificationTitle(reminder(kind, null), i18n)).toBe(title);
    });
});

describe("the title of a reminder about a citizen's appeal", () => {
    it.each(["AppealToReturn", "AppealFirstReview", "AppealExtensionNotice"] as const)("names the day when it has one: %s", (kind) => {
        expect(notificationTitle(reminder(kind, "2026-12-30"), i18n)).toContain("30.12.2026");
        expect(notificationTitle(reminder(kind, null), i18n)).not.toMatch(/\d|null/);
    });
});

describe("the title of a notification with a machine value", () => {
    it.each([
        ["DocumentDeadlineSoon", "2026-12-31", "Документ чекає на Вас до 31.12.2026"],
        ["DocumentDeadlineSoon", null, "Наближається строк документа, який чекає на Вас"],
        ["DocumentDeadlineMoved", "2026-12-31", "Новий строк документа: до 31.12.2026"],
        ["DocumentDeadlineMoved", "колись", "Строк документа змінено"],
        ["ResolutionDueSoon", "2026-12-31;3", "Виконайте доручення до 31.12.2026. Робочих днів до строку: 3"],
        ["ResolutionDueSoon", "2026-12-31;0", "Виконайте доручення до 31.12.2026"],
        ["ResolutionDueSoon", null, "Наближається строк Вашого доручення"],
        ["ResolutionOverdue", "2026-12-31;2", "Ваше доручення прострочено. Робочих днів після строку: 2"],
        ["ResolutionOverdue", "2026-12-31", "Ваше доручення прострочено"],
        ["ResolutionOverdueForAuthor", "2026-12-31;2", "Виконавці прострочили Ваше доручення. Робочих днів після строку: 2"],
        ["ResolutionOverdueForAuthor", null, "Виконавці прострочили Ваше доручення"],
        ["ResolutionDueMoved", "2026-12-31", "Новий строк доручення: до 31.12.2026"],
        ["ResolutionDueMoved", null, "Строк доручення змінено"],
        ["ContractNoticeDeadline", null, "Договір продовжиться автоматично, якщо не повідомити про непродовження"],
        ["AppealDueSoon", "2026-12-31", "Розгляньте звернення громадянина до 31.12.2026"],
        ["AppealDueSoon", null, "Наближається строк розгляду звернення громадянина"],
        ["AppealToReturn", "2026-12-31", "Поверніть звернення заявнику до 31.12.2026"],
        ["AppealToReturn", null, "Поверніть звернення заявнику"],
        ["AppealFirstReview", "2026-12-31", "Перевірте до 31.12.2026, чи не треба переслати звернення"],
        ["AppealFirstReview", null, "Перевірте, чи не треба переслати звернення"],
        ["AppealExtensionNotice", "2026-12-31", "До 31.12.2026 дайте відповідь на запит або письмово повідомте про продовження"],
        ["AppealExtensionNotice", null, "Дайте відповідь на запит або письмово повідомте про продовження"],
        ["TicketStatusChanged", "constructor", "Статус звернення до підтримки змінено"],
        ["TicketStatusChanged", "Resolved", "Статус звернення до підтримки: Вирішено"],
    ] as const)("%s with %s", (kind, code, title) => {
        expect(notificationTitle(reminder(kind, code), i18n)).toBe(title);
    });

    it.each([
        ["ChatMessage", 1, "Нове повідомлення"],
        ["ChatMessage", 4, "Нові повідомлення: 4"],
        ["DocumentComment", 1, "Новий коментар до документа"],
        ["DocumentComment", 4, "Нові коментарі до документа: 4"],
    ] as const)("%s of %d", (kind, count, title) => {
        expect(notificationTitle({ ...reminder(kind, null), count }, i18n)).toBe(title);
    });
});

describe("the title of a notification about a deal", () => {
    it.each(["DealJoined", "DealDocumentAdded", "DealOfferMade", "DealOfferAccepted", "DealOfferDeclined"] as const)(
        "says what happened in words of its own: %s",
        (kind) => {
            const title = notificationTitle({ ...reminder(kind, null), subject: "Постачання", link: "/deals/deal-1" }, i18n);
            expect(title).toMatch(/угод|файл/i);
            expect(title).not.toContain(kind);
        },
    );
});
