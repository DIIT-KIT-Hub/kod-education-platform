import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { answerQuestion } from "@/features/documents/testing/helpers";
import { DocumentLinks } from "./DocumentLinks";

/**
 * A link of the document.
 * @param changes What differs.
 * @returns The link.
 */
function makeLink(changes: Partial<Schemas["DocumentLinkDto"]> = {}): Schemas["DocumentLinkDto"] {
    return {
        id: "link-1",
        kind: "Replaces",
        isIncoming: false,
        documentId: "doc-2",
        registrationNumber: "2025/000017",
        title: "Торішній наказ",
        status: "Signed",
        ...changes,
    };
}

/**
 * A document the search finds.
 * @param id The identifier.
 * @param title The name.
 * @returns The document.
 */
function makeFound(id: string, title: string): Schemas["DocumentListItemDto"] {
    return {
        id,
        registrationNumber: "2026/000009",
        title,
        type: { id: "type-order", name: "Наказ" },
        tags: [],
        status: "Signed",
        authorName: "Коваленко Марія",
        unitName: "Відділ кадрів",
        createdAt: "2026-11-01T09:30:00Z",
        signedCount: 1,
        signersCount: 1,
        awaitedRole: null,
        canAct: false,
        submittedAt: null,
        authorPhotoId: null,
        archivedFrom: null,
        dueAt: null,
        annexCount: 0,
        packageId: null,
        snippet: null,
        origin: "Created",
    };
}

describe("DocumentLinks", () => {
    it("words a link by its direction and lets only the document that made it take it off", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", {
            items: [makeLink(), makeLink({ id: "link-2", isIncoming: true, documentId: "doc-3", title: "Новий наказ" })],
            destroyed: [],
            canEdit: true,
        });
        renderPage(<DocumentLinks documentId="doc-1" />);

        const older = (await screen.findByRole("link", { name: "Торішній наказ" })).closest("li") as HTMLElement;
        expect(within(older).getByText("Замінює")).toBeInTheDocument();
        expect(within(older).getByRole("link")).toHaveAttribute("href", "/documents/doc-2");
        const newer = screen.getByRole("link", { name: "Новий наказ" }).closest("li") as HTMLElement;
        expect(within(newer).getByText("Замінено документом")).toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: /^Прибрати зв'язок/ })).toHaveLength(1);
    });

    it("keeps the number of a linked document that was destroyed, with the act", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", {
            items: [],
            destroyed: [
                {
                    id: "gone-1",
                    kind: "Replaces",
                    isIncoming: false,
                    registrationNumber: "2019/000004",
                    title: "Давній наказ",
                    actName: "2025/1",
                    destroyedAt: "2025-03-01T10:00:00Z",
                },
            ],
            canEdit: false,
        });
        renderPage(<DocumentLinks documentId="doc-1" />);

        expect(await screen.findByText("Давній наказ")).toBeInTheDocument();
        expect(screen.getByText("№ 2019/000004")).toBeInTheDocument();
        expect(screen.getByText(/^Знищено за актом 2025\/1/)).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
    });

    it("shows ten documents at once, the destroyed ones last", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", {
            items: Array.from({ length: 10 }, (_, index) => makeLink({ id: `link-${index}`, title: `Наказ ${index}` })),
            destroyed: [
                {
                    id: "gone-1",
                    kind: "Replaces",
                    isIncoming: false,
                    registrationNumber: "2019/000004",
                    title: "Давній наказ",
                    actName: "2025/1",
                    destroyedAt: "2025-03-01T10:00:00Z",
                },
            ],
            canEdit: false,
        });
        const { user } = renderPage(<DocumentLinks documentId="doc-1" />);

        expect(await screen.findAllByRole("link", { name: /^Наказ/ })).toHaveLength(10);
        expect(screen.queryByText("Давній наказ")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(screen.getByText("Давній наказ")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: /^Наказ/ })).not.toBeInTheDocument();
    });

    it("shows nothing to a reader of a document without links", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/links", { items: [], destroyed: [], canEdit: false });
        renderPage(<DocumentLinks documentId="doc-1" />);

        await waitFor(() => expect(calls).toHaveLength(1));
        await waitFor(() => expect(screen.queryByText("Пов'язані документи")).not.toBeInTheDocument());
    });

    it("finds a document by two letters, asks the server to leave out the document itself, and links it", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", { items: [], destroyed: [], canEdit: true });
        const searched = mockApi("get", "/api/v1/documents", makePage([makeFound("doc-2", "Торішній наказ")]));
        const added = mockApi("post", "/api/v1/documents/{id}/links", 204);
        const { user } = renderPage(<DocumentLinks documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Пов'язати документ" }));
        expect(screen.getByRole("button", { name: "Пов'язати" })).toBeDisabled();
        await user.click(screen.getByRole("combobox", { name: "Цей документ" }));
        // Only the cabinet links an act of annulment to its document.
        expect(screen.queryByRole("option", { name: "Анулює документ" })).not.toBeInTheDocument();
        await user.keyboard("{Escape}");
        await chooseOption(user, "Цей документ", "Замінює");
        await user.type(screen.getByRole("searchbox"), "на{Enter}");
        await user.click(await screen.findByRole("button", { name: /Торішній наказ/ }));
        expect(searched.every((call) => call.query.getAll("Exclude").join() === "doc-1")).toBe(true);
        expect(searched.at(-1)?.query.get("Scope")).toBe("Accessible");
        expect(searched.every((call) => (call.query.get("Search") ?? "").length >= 2)).toBe(true);
        await user.click(screen.getByRole("button", { name: "Пов'язати" }));

        expect(await screen.findByText("Документи пов'язано")).toBeInTheDocument();
        expect(added[0]?.body).toEqual({ documentId: "doc-2", kind: "Replaces" });
    });

    it("keeps the window open when the link is refused", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", { items: [], destroyed: [], canEdit: true });
        mockApi("get", "/api/v1/documents", makePage([makeFound("doc-2", "Торішній наказ")]));
        mockApi("post", "/api/v1/documents/{id}/links", () => problem(409, "document_link_exists", "Такий зв'язок уже є."));
        const { user } = renderPage(<DocumentLinks documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Пов'язати документ" }));
        await user.type(screen.getByRole("searchbox"), "наказ{Enter}");
        await user.click(await screen.findByRole("button", { name: /Торішній наказ/ }));
        await user.click(screen.getByRole("button", { name: "Пов'язати" }));

        expect(await screen.findByText("Такий зв'язок уже є.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Пов'язати" })).toBeEnabled());
    });

    it("takes a link off once it is confirmed", async () => {
        mockApi("get", "/api/v1/documents/{id}/links", { items: [makeLink()], destroyed: [], canEdit: true });
        const removed = mockApi("delete", "/api/v1/documents/{id}/links/{linkId}", 204);
        const { user } = renderPage(<DocumentLinks documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Прибрати зв'язок: Торішній наказ" }));
        await answerQuestion(user, "Прибрати зв'язок");

        expect(await screen.findByText("Зв'язок прибрано")).toBeInTheDocument();
        expect(removed[0]?.path).toBe("/api/v1/documents/doc-1/links/link-1");
    });
});
