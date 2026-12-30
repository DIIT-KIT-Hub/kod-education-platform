import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { makeOrdered, orderedText } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCase } from "@/features/casefiles/testing/helpers";
import { CaseFilePage } from "./CaseFilePage";

/**
 * Renders the page of a case.
 * @param caseFile The case.
 * @param inventory The lines of its inventory.
 * @returns The rendered page and the recorded calls of the inventory.
 */
function renderCase(caseFile: Schemas["CaseFileDetailsDto"], inventory: Schemas["CaseInventoryItemDto"][] = []) {
    mockApi("get", "/api/v1/case-files/{id}", caseFile);
    const lines = mockApi("get", "/api/v1/case-files/{id}/inventory", makePage(inventory));
    mockApi("get", "/api/v1/case-files/{id}/evidence", noEvidence);
    return { ...renderPage(<CaseFilePage />, { path: "/case-files/:id", url: "/case-files/case-1" }), lines };
}

/** The evidence of a cabinet that stamps no cases. */
const noEvidence: Schemas["CaseEvidenceDto"] = {
    isEnabled: false,
    state: "None",
    firstStampedAt: null,
    lastStampedAt: null,
    authority: null,
    authorityValidUntil: null,
    renewalCount: 0,
    renewAt: null,
    fileCount: 0,
    digest: null,
    failure: null,
    failedAt: null,
    nextAttemptAt: null,
};

/** A line of a document that is still there. */
const line: Schemas["CaseInventoryItemDto"] = {
    position: 1,
    registrationNumber: "2026/000001",
    registeredAt: "2026-02-01T09:00:00Z",
    documentId: "doc-1",
    title: "Наказ про відпустки",
    actName: null,
    fileSha256: null,
};

describe("CaseFilePage", () => {
    it("shows the inventory: a document, a destroyed one and one the person may not see", async () => {
        renderCase(makeCase(), [
            line,
            { ...line, position: 2, documentId: null, title: "Старий наказ", actName: "2025/1" },
            { ...line, position: 3, registrationNumber: "2026/000003", documentId: null, title: null },
        ]);

        expect(await screen.findByRole("link", { name: "Наказ про відпустки" })).toHaveAttribute("href", "/documents/doc-1");
        expect(screen.getByText("Знищено за актом 2025/1")).toBeInTheDocument();
        expect(screen.getByText("Ви не маєте доступу до цього документа")).toBeInTheDocument();
        expect(screen.getByText("2026/000003")).toBeInTheDocument();
    });

    it("sorts the inventory by every column and opens a document by its row", async () => {
        const { lines, user } = renderCase(makeCase(), [line]);
        const table = await screen.findByRole("table", { name: "Внутрішній опис справи" });
        expect(lines[0]?.query.has("sortBy")).toBe(false);

        const keys = [
            ["Документ", "title"],
            ["№ з/п", "position"],
            ["Номер", "number"],
            ["Зареєстровано", "registered"],
        ] as const;
        for (const [title, key] of keys) {
            await user.click(within(table).getByRole("button", { name: title }));
            await waitFor(() => expect(lines.at(-1)?.query.get("sortBy")).toBe(key));
        }

        await user.click(within(table).getByRole("button", { name: "Зареєстровано" }));
        await waitFor(() => expect(lines.at(-1)?.query.get("descending")).toBe("true"));

        await user.click(within(table).getByText("2026/000001"));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("closes the case only after a confirmation", async () => {
        const closed = mockApi("post", "/api/v1/case-files/{id}/closure", 204);
        const { user } = renderCase(makeCase());

        await user.click(await screen.findByRole("button", { name: "Закрити справу" }));
        expect(closed).toHaveLength(0);
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Закрити справу" }));

        expect(await screen.findByText("Справу закрито")).toBeInTheDocument();
        expect(closed).toHaveLength(1);
    });

    it("says why a case cannot be closed", async () => {
        mockApi("post", "/api/v1/case-files/{id}/closure", () =>
            problem(409, "casefile_unfinished", "Документ 2026/000001 ще не завершено."),
        );
        const { user } = renderCase(makeCase());

        await user.click(await screen.findByRole("button", { name: "Закрити справу" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Закрити справу" }));

        expect(await screen.findByText("Документ 2026/000001 ще не завершено.")).toBeInTheDocument();
    });

    it("orders the archive package of a closed case and records its transfer", async () => {
        const ordered = mockApi("post", "/api/v1/case-files/{id}/archive", makeOrdered);
        const transferred = mockApi("post", "/api/v1/case-files/{id}/transfer", 204);
        const { user } = renderCase(makeCase({ state: "Closed", closedAt: "2026-12-20T09:00:00Z" }));

        await user.click(await screen.findByRole("button", { name: "Підготувати архівний пакет" }));
        expect(await screen.findByText(orderedText)).toBeInTheDocument();
        expect(ordered.map(({ path }) => path)).toEqual(["/api/v1/case-files/case-1/archive"]);

        await user.click(screen.getByRole("button", { name: "Передано до архіву" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Позначити переданою" }));
        await waitFor(() => expect(transferred).toHaveLength(1));
    });

    it("places a hold with a reason and lifts one", async () => {
        const placed = mockApi("post", "/api/v1/case-files/{id}/holds", 204);
        const lifted = mockApi("delete", "/api/v1/legal-holds/{id}", 204);
        const { user } = renderCase(
            makeCase({
                isHeld: true,
                holds: [
                    {
                        id: "hold-1",
                        caseFileId: "case-1",
                        documentNumber: null,
                        reason: "Судовий спір",
                        placedAt: "2026-12-01T09:00:00Z",
                        placedByName: "Керівник Кирило",
                    },
                ],
            }),
        );

        expect(await screen.findByText("Судовий спір")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Заборонити знищення" }));
        const dialog = await screen.findByRole("dialog");
        await user.click(within(dialog).getByRole("button", { name: "Заборонити знищення" }));
        expect(await within(dialog).findByText("Вкажіть причину.")).toBeInTheDocument();
        expect(placed).toHaveLength(0);

        await user.type(within(dialog).getByRole("textbox", { name: /^Причина/ }), "Перевірка");
        await user.click(within(dialog).getByRole("button", { name: "Заборонити знищення" }));
        await waitFor(() => expect(placed[0]?.body).toEqual({ reason: "Перевірка" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

        await user.click(screen.getByRole("button", { name: "Зняти заборону" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Зняти заборону" }));
        await waitFor(() => expect(lifted[0]?.path).toBe("/api/v1/legal-holds/hold-1"));
    });

    it("shows ten holds at a time", async () => {
        const holds = Array.from({ length: 11 }, (_, index) => ({
            id: `hold-${index + 1}`,
            caseFileId: "case-1",
            documentNumber: null,
            reason: `Перевірка ${index + 1}`,
            placedAt: "2026-12-01T09:00:00Z",
            placedByName: "Керівник Кирило",
        }));
        const { user } = renderCase(makeCase({ holds }));

        expect(await screen.findByText("Перевірка 10")).toBeInTheDocument();
        expect(screen.queryByText("Перевірка 11")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(await screen.findByText("Перевірка 11")).toBeInTheDocument();
        expect(screen.queryByText("Перевірка 10")).not.toBeInTheDocument();
    });

    it("shows a reader the facts alone", async () => {
        renderCase(makeCase({ canKeep: false, canHold: false }));

        expect(await screen.findByRole("heading", { level: 1, name: "Накази з кадрових питань" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Закрити справу" })).not.toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Внутрішній опис справи" })).not.toBeInTheDocument();
    });

    it("says that a case is not there", async () => {
        mockApi("get", "/api/v1/case-files/{id}", () => problem(404, "not_found"));
        renderPage(<CaseFilePage />, { path: "/case-files/:id", url: "/case-files/case-1" });

        expect(await screen.findByText("Справу не знайдено")).toBeInTheDocument();
    });
});
