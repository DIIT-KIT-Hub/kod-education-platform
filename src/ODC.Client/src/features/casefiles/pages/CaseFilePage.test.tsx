import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { makeCase } from "@/features/casefiles/testing/helpers";
import { CaseFilePage } from "./CaseFilePage";

/**
 * Renders the page of a case.
 * @param caseFile The case.
 * @param inventory The lines of its inventory.
 * @returns The rendered page.
 */
function renderCase(caseFile: Schemas["CaseFileDetailsDto"], inventory: Schemas["CaseInventoryItemDto"][] = []) {
    mockApi("get", "/api/v1/case-files/{id}", caseFile);
    mockApi("get", "/api/v1/case-files/{id}/inventory", makePage(inventory));
    mockApi("get", "/api/v1/case-files/{id}/evidence", noEvidence);
    return renderPage(<CaseFilePage />, { path: "/case-files/:id", url: "/case-files/case-1" });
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

    it("downloads the archive package of a closed case and records its transfer", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/case-files/{id}/archive", file("case.zip"));
        const transferred = mockApi("post", "/api/v1/case-files/{id}/transfer", 204);
        const { user } = renderCase(makeCase({ state: "Closed", closedAt: "2026-12-20T09:00:00Z" }));

        await user.click(await screen.findByRole("button", { name: "Завантажити архівний пакет" }));
        await waitFor(() => expect(saved.map((item) => item.name)).toEqual(["case.zip"]));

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
