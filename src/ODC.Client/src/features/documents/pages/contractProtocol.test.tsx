import { fireEvent, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { makeProfile, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCapture, makeTypeOption, typeIds } from "@/features/documents/testing/helpers";
import { DocumentEditorPage } from "./DocumentEditorPage";

/** The unit of the author. */
const unit: Schemas["UnitOptionDto"] = { id: "unit-1", name: "Відділ постачання", code: "SUP", isOrganization: false, depth: 1 };

/**
 * The contract the protocol is made to: one signer and one counterparty.
 * @returns The document.
 */
function contract(): Partial<Schemas["DocumentDetailsDto"]> {
    return {
        id: "doc-1",
        registrationNumber: "2026/000007",
        title: "Договір постачання",
        author: makeUserRef(),
        counterparties: [{ id: "c-1", name: "ТОВ «Папір»" }],
        stages: [
            {
                number: 1,
                isCurrent: true,
                daysLimit: null,
                dueAt: null,
                addressees: [],
                conditions: [],
                participants: [
                    {
                        userId: "u-1",
                        fullName: "Коваль Ірина",
                        position: "Директор",
                        role: "Sign",
                        status: "Pending",
                        decidedAt: null,
                        comment: null,
                        photoId: null,
                        waitingSince: null,
                        actedBy: null,
                        addressId: null,
                        addressName: null,
                        external: null,
                    },
                ],
            },
        ],
    };
}

/**
 * Opens the editor from the card of the contract and adds the file.
 * @returns The page.
 */
async function openEditor() {
    const page = renderPage(<DocumentEditorPage />, { path: "/documents/new", url: "/documents/new?disagreementsTo=doc-1" });
    await screen.findByRole("textbox", { name: "Назва" });
    const input = page.container.querySelector<HTMLInputElement>('input[type="file"]') as HTMLInputElement;
    await page.user.upload(input, new File(["%PDF-1.7"], "protokol.pdf", { type: "application/pdf" }));
    return page;
}

beforeEach(() => {
    mockApi("post", "/api/v1/documents/readings", makeCapture());
    mockApi("get", "/api/v1/documents/{id}", contract() as Schemas["DocumentDetailsDto"]);
    mockApi("get", "/api/v1/saved-routes", []);
    mockApi("get", "/api/v1/documents/author-units", [unit]);
    mockApi("get", "/api/v1/profile", makeProfile());
    mockApi("get", "/api/v1/document-types", [makeTypeOption(typeIds.memo, "Службова записка")]);
    mockApi("get", "/api/v1/document-templates", []);
});

describe("a protocol of disagreements in the editor", () => {
    it("starts with what the contract holds and is linked before it is sent", async () => {
        const order: string[] = [];
        const created = mockApi("post", "/api/v1/documents", () => {
            order.push("draft");
            return Response.json({ id: "doc-9" });
        });
        const linked = mockApi("post", "/api/v1/documents/{id}/links", () => {
            order.push("link");
            return Response.json({ id: "link-1" });
        });
        mockApi("put", "/api/v1/documents/{id}/status", () => {
            order.push("sent");
            return new Response(null, { status: 204 });
        });
        const { user } = await openEditor();

        expect(screen.getByRole("textbox", { name: "Назва" })).toHaveValue("Протокол розбіжностей до договору № 2026/000007");
        expect(screen.getByText("Коваль Ірина")).toBeInTheDocument();
        expect(screen.getByText("ТОВ «Папір»")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відкрити договір" })).toHaveAttribute("href", "/documents/doc-1");
        await user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        expect(await navigatedTo()).toBe("/documents/doc-9");
        expect(order).toEqual(["draft", "link", "sent"]);
        expect((created[0]?.body as FormData).get("submit")).toBe("false");
        expect(linked[0]?.path).toBe("/api/v1/documents/doc-9/links");
        expect(linked[0]?.body).toEqual({ documentId: "doc-1", kind: "DisagreementsTo" });
    });

    it("stays a draft with its annexes when it cannot be linked (R11-E04)", async () => {
        mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const added = mockApi("post", "/api/v1/documents/{id}/annexes", { id: "a-1" });
        mockApi("post", "/api/v1/documents/{id}/links", problem(404, "not_found", "Документ не знайдено."));
        const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
        const { user } = await openEditor();
        const annexes = screen.getByText("Додати додатки").closest("label")?.querySelector('input[type="file"]');
        fireEvent.change(annexes as HTMLInputElement, { target: { files: [new File(["%PDF"], "Кошторис.pdf")] } });

        await user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        expect(await screen.findByText(/Чернетку збережено, але не пов'язано з договором/)).toBeInTheDocument();
        await waitFor(async () => expect(await navigatedTo()).toBe("/documents/doc-9"));
        expect(added.map(({ body }) => (body as FormData).get("title"))).toEqual(["Кошторис"]);
        expect(sent).toHaveLength(0);
        // The document was not sent, and nothing says that it was.
        expect(screen.queryByText(/надіслано на підпис/)).not.toBeInTheDocument();
    });
});
