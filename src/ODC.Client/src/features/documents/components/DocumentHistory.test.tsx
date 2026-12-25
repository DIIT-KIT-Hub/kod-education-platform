import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { DocumentHistory } from "./DocumentHistory";

/**
 * An event of the history.
 * @param overrides Changed fields.
 * @returns The event.
 */
function makeEvent(overrides: Partial<Schemas["DocumentHistoryEventDto"]> = {}): Schemas["DocumentHistoryEventDto"] {
    return {
        type: "Sent",
        moment: "2026-11-01T09:30:00Z",
        actor: makeUserRef(),
        position: "Начальник відділу",
        reason: null,
        signaturesCount: null,
        dueAt: null,
        note: null,
        onBehalfOf: null,
        replacedBy: null,
        ...overrides,
    };
}

describe("DocumentHistory", () => {
    it("tells what happened, who did it and when", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: [
                makeEvent({ type: "SignaturesAnnulled", reason: "FileReplaced", signaturesCount: 2 }),
                makeEvent({ type: "Completed", actor: null }),
            ],
            isWhole: true,
            isTruncated: false,
        });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText("Підписи анульовано: 2")).toBeInTheDocument();
        expect(screen.getByText("Маршрут завершено")).toBeInTheDocument();
        expect(screen.getByText("Коваленко Марія Андріївна")).toBeInTheDocument();
        expect(screen.getAllByText("01.11.2026, 11:30")).toHaveLength(2);
        expect(screen.getByRole("heading", { name: "Історія" })).toBeInTheDocument();
    });

    it("names the steps of an annulment", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: [
                makeEvent({ type: "Annulled", actor: null }),
                makeEvent({ type: "AnnulmentStarted" }),
                makeEvent({ type: "AnnulmentDeclined", actor: null }),
            ],
            isWhole: true,
            isTruncated: false,
        });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText("Документ анульовано за згодою сторін")).toBeInTheDocument();
        expect(screen.getByText("Розпочато анулювання за згодою сторін")).toBeInTheDocument();
        expect(screen.getByText("Анулювання не відбулося")).toBeInTheDocument();
    });

    it("tells the new deadline and why it was changed", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: [makeEvent({ type: "DeadlineMoved", dueAt: "2027-01-12T21:59:59Z", note: "Підписант у відпустці" })],
            isWhole: true,
            isTruncated: false,
        });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText("Строк змінено")).toBeInTheDocument();
        expect(screen.getByText("Новий строк: до 12.01.2027")).toBeInTheDocument();
        expect(screen.getByText("Причина: Підписант у відпустці")).toBeInTheDocument();
    });

    it("tells the skipped stages of one sending apart, each with its reason", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: [
                makeEvent({ type: "StageSkipped", signaturesCount: 2, note: "Сума 80 000 ≤ 100 000" }),
                makeEvent({ type: "StageSkipped", signaturesCount: 3, note: "Терміново: Ні" }),
            ],
            isWhole: true,
            isTruncated: false,
        });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText("Етап пропущено: 2")).toBeInTheDocument();
        expect(screen.getByText("Причина: Сума 80 000 ≤ 100 000")).toBeInTheDocument();
        expect(screen.getByText("Етап пропущено: 3")).toBeInTheDocument();
    });

    it("tells who acted for whom and who replaced whom", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: [
                makeEvent({ type: "Reassigned", onBehalfOf: "Бондар Олег", replacedBy: "Шевчук Петро" }),
                makeEvent({ type: "Approved", onBehalfOf: "Бондар Олег" }),
            ],
            isWhole: true,
            isTruncated: false,
        });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText("Учасника замінено")).toBeInTheDocument();
        expect(screen.getByText("Було: Бондар Олег. Стало: Шевчук Петро")).toBeInTheDocument();
        expect(screen.getByText("Коваленко Марія Андріївна за: Бондар Олег (заміщення)")).toBeInTheDocument();
    });

    it("folds a long history and says that the earliest events are left out", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", {
            events: Array.from({ length: 9 }, (_, index) => makeEvent({ moment: `2026-11-0${9 - index}T09:30:00Z` })),
            isWhole: true,
            isTruncated: true,
        });
        const { user } = renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findAllByText("Надіслано за маршрутом")).toHaveLength(5);
        expect(screen.queryByText(/Найраніші зміни не показано/)).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Показати всю історію (9)" }));

        expect(screen.getAllByText("Надіслано за маршрутом")).toHaveLength(9);
        expect(screen.getByText(/Найраніші зміни не показано/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Показати лише останні події" })).toHaveAttribute("aria-expanded", "true");
    });

    it("tells a participant that they read a part of it", async () => {
        mockApi("get", "/api/v1/documents/{id}/history", { events: [makeEvent()], isWhole: false, isTruncated: false });
        renderPage(<DocumentHistory documentId="doc-1" />);

        expect(await screen.findByText(/відколи Вас додано до маршруту/)).toBeInTheDocument();
    });
});
