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

        expect(plain).not.toContain("розбіжності");
        expect(disputed).toContain("розбіжності не врегульовано");
        expect(disputed).not.toContain("+");
    });

    it("does without a day", () => {
        expect(notificationTitle(reminder("ContractExpiring", null), i18n)).toBe("Строк дії договору закінчується");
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
