import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCaseOption } from "@/features/documents/testing/helpers";
import { DocumentCase } from "./DocumentCase";

/** The document of the card. */
const document = { id: "doc-1", title: "Наказ про відпустки", registrationNumber: "2026/000001" };

/** What a reader sees of a document in a case. */
const filed: Schemas["DocumentCaseFileDto"] = {
    caseFile: { id: "case-1", year: 2026, index: "01-05", title: "Накази з кадрових питань", state: "Open" },
    filedAt: "2026-12-10T09:00:00Z",
    isHeld: false,
    holds: [],
    canFile: false,
    canHold: false,
};

/**
 * Renders the card.
 * @param answer What differs from a document in a case.
 * @returns The rendered card and the reads of the case.
 */
function renderCase(answer: Partial<Schemas["DocumentCaseFileDto"]> = {}) {
    const calls = mockApi("get", "/api/v1/documents/{id}/case-file", { ...filed, ...answer });
    return { calls, ...renderPage(<DocumentCase document={document} />) };
}

describe("DocumentCase", () => {
    it("shows a reader the case alone", async () => {
        renderCase();

        expect(await screen.findByRole("link", { name: "Накази з кадрових питань" })).toHaveAttribute("href", "/case-files/case-1");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows nothing where there is no case and nothing to do", async () => {
        const { calls } = renderCase({ caseFile: null, filedAt: null });

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByText("Справа")).not.toBeInTheDocument();
    });

    it("puts the document into an open case the person keeps", async () => {
        const options = mockApi("get", "/api/v1/case-files", makePage([makeCaseOption()]));
        const put = mockApi("put", "/api/v1/documents/{id}/case-file", 204);
        const { user } = renderCase({ caseFile: null, filedAt: null, canFile: true });

        await user.click(await screen.findByRole("button", { name: "Покласти до справи" }));
        const dialog = await screen.findByRole("dialog");
        expect(within(dialog).getByRole("button", { name: "Покласти до справи" })).toBeDisabled();
        await user.click(await within(dialog).findByRole("button", { name: /Листування з установами/ }));
        await user.click(within(dialog).getByRole("button", { name: "Покласти до справи" }));

        expect(await screen.findByText("Документ покладено до справи 02-01")).toBeInTheDocument();
        expect(put[0]?.body).toEqual({ caseFileId: "case-7" });
        expect(options[0]?.query.get("Kept")).toBe("true");
        expect(options[0]?.query.get("State")).toBe("Open");
    });

    it("keeps the window with the reason of a refusal", async () => {
        mockApi("get", "/api/v1/case-files", makePage([makeCaseOption()]));
        mockApi("put", "/api/v1/documents/{id}/case-file", () => problem(400, "validation", "Справу вже закрито."));
        const { user } = renderCase({ canFile: true });

        await user.click(await screen.findByRole("button", { name: "Перемістити до іншої справи" }));
        const dialog = await screen.findByRole("dialog");
        await user.click(await within(dialog).findByRole("button", { name: /Листування з установами/ }));
        await user.click(within(dialog).getByRole("button", { name: "Покласти до справи" }));

        expect(await within(dialog).findByText("Справу вже закрито.")).toBeInTheDocument();
        expect(within(dialog).getByRole("button", { name: "Спробувати решту ще раз" })).toBeEnabled();
    });

    it("places a hold with a reason and lifts one", async () => {
        const placed = mockApi("post", "/api/v1/documents/{id}/legal-holds", 204);
        const lifted = mockApi("delete", "/api/v1/legal-holds/{id}", 204);
        const { user } = renderCase({
            isHeld: true,
            canHold: true,
            holds: [
                {
                    id: "hold-1",
                    caseFileId: null,
                    documentNumber: "2026/000001",
                    reason: "Судовий спір",
                    placedAt: "2026-12-01T09:00:00Z",
                    placedByName: "Керівник Кирило",
                },
            ],
        });

        expect(await screen.findByText("Судовий спір")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Заборонити знищення" }));
        const dialog = await screen.findByRole("dialog");
        await user.type(within(dialog).getByRole("textbox", { name: /^Причина/ }), "Перевірка");
        await user.click(within(dialog).getByRole("button", { name: "Заборонити знищення" }));
        await waitFor(() => expect(placed[0]?.body).toEqual({ reason: "Перевірка" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

        await user.click(screen.getByRole("button", { name: "Зняти заборону" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Зняти заборону" }));
        await waitFor(() => expect(lifted[0]?.path).toBe("/api/v1/legal-holds/hold-1"));
    });
});
