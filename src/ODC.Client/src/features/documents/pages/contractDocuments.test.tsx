import { screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { makeContract } from "@/shared/contracts/testing";
import { makeProfile, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { inTurn, makeCapture, makeTypeOption, typeIds } from "@/features/documents/testing/helpers";
import { DocumentEditorPage } from "./DocumentEditorPage";

/** The unit of the author. */
const unit: Schemas["UnitOptionDto"] = { id: "unit-1", name: "Відділ постачання", code: "SUP", isOrganization: false, depth: 1 };

/**
 * A draft of a contract with one signer.
 * @returns The edit model.
 */
function draft(): Schemas["DocumentEditModelDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2026/000007",
        title: "Договір постачання",
        description: null,
        type: { id: typeIds.contract, name: "Договір" },
        fields: [],
        tags: [],
        counterparties: [],
        status: "Draft",
        unit,
        signature: { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: false },
        stages: inTurn({
            person: { id: "u-1", fullName: "Ірина Коваль", email: "u-1@example.com", position: "Директор", photoId: null },
            role: "Sign" as const,
            addressee: null,
            invitee: null,
        }),
        file: { fileName: "dohovir.pdf", contentType: "application/pdf", size: 2048, sha256: "aa", isPdf: true, isTextTruncated: false },
        signedBy: [],
        templateId: null,
        bodyHtml: null,
        awaitsFile: false,
        revision: 1,
    };
}

/**
 * Opens the editor of the draft.
 * @returns The page.
 */
function renderDraft() {
    mockApi("get", "/api/v1/documents/{id}/edit", draft());
    mockApi("get", "/api/v1/documents/{id}/contract", makeContract({ canEdit: true }));
    return renderPage(<DocumentEditorPage />, { path: "/documents/:id/edit", url: "/documents/doc-1/edit" });
}

beforeEach(() => {
    mockApi("post", "/api/v1/documents/readings", makeCapture());
    mockApi("get", "/api/v1/saved-routes", []);
    mockApi("get", "/api/v1/documents/author-units", [unit]);
    mockApi("get", "/api/v1/contracts/units", [unit]);
    mockApi("get", "/api/v1/profile", makeProfile());
    mockApi("get", "/api/v1/document-types", [
        makeTypeOption(typeIds.memo, "Службова записка"),
        makeTypeOption(typeIds.contract, "Договір", { isContract: true }),
    ]);
    mockApi("get", "/api/v1/documents/{id}/annexes", []);
    mockApi("get", "/api/v1/document-templates", []);
});

describe("the terms of a contract in the editor", () => {
    it("are asked for only when the type is a contract and saved after the draft", async () => {
        const order: string[] = [];
        mockApi("post", "/api/v1/documents", () => {
            order.push("draft");
            return Response.json({ id: "doc-9" });
        });
        const terms = mockApi("put", "/api/v1/documents/{id}/contract", () => {
            order.push("terms");
            return new Response(null, { status: 204 });
        });
        const { user, container } = renderPage(<DocumentEditorPage />, { path: "/documents/new" });
        await screen.findByRole("textbox", { name: "Назва" });
        expect(screen.queryByText("Умови договору")).not.toBeInTheDocument();

        await chooseOption(user, "Вид документа", "Договір");
        const input = container.querySelector<HTMLInputElement>('input[type="file"]') as HTMLInputElement;
        await user.upload(input, new File(["%PDF-1.7"], "dohovir.pdf", { type: "application/pdf" }));
        await user.type(await screen.findByRole("textbox", { name: "Сума" }), "1000");
        await user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));
        expect(await screen.findByText("Вкажіть предмет договору.")).toBeInTheDocument();
        expect(order).toEqual([]);

        await user.type(screen.getByRole("textbox", { name: /Предмет договору/ }), "Постачання");
        await user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await navigatedTo()).toBe("/documents/doc-9");
        expect(order).toEqual(["draft", "terms"]);
        expect(terms[0]?.path).toBe("/api/v1/documents/doc-9/contract");
        expect(terms[0]?.body).toMatchObject({ subject: "Постачання", amount: 1000, currency: "UAH", shownChangedAt: null });
    });

    it("are saved before the document is sent", async () => {
        const order: string[] = [];
        const updated = mockApi("put", "/api/v1/documents/{id}", () => {
            order.push("document");
            return new Response(null, { status: 204 });
        });
        const terms = mockApi("put", "/api/v1/documents/{id}/contract", () => {
            order.push("terms");
            return new Response(null, { status: 204 });
        });
        const sent = mockApi("put", "/api/v1/documents/{id}/status", () => {
            order.push("sent");
            return new Response(null, { status: 204 });
        });
        const { user } = renderDraft();

        const number = await screen.findByRole("textbox", { name: "Номер договору" });
        await user.clear(number);
        await user.type(number, "16/П");
        await user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));

        expect(await navigatedTo()).toBe("/documents/doc-1");
        expect(order).toEqual(["document", "terms", "sent"]);
        // The save made the next revision, and that one is sent.
        expect(sent[0]?.body).toEqual({ status: "InSigning", revision: 2, annexRevisions: [] });
        expect((updated[0]?.body as FormData).get("submit")).toBe("false");
        expect(terms[0]?.body).toMatchObject({ number: "16/П", shownChangedAt: "2026-02-01T10:00:00Z" });
    });

    it("are left alone when nobody touched them", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const terms = mockApi("put", "/api/v1/documents/{id}/contract", 204);
        const { user } = renderDraft();

        await screen.findByRole("textbox", { name: "Номер договору" });
        await user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));

        await waitFor(() => expect(updated).toHaveLength(1));
        expect((updated[0]?.body as FormData).get("submit")).toBe("true");
        expect(terms).toHaveLength(0);
    });

    it("stay in the form when the server refuses them, and nothing is sent", async () => {
        mockApi("put", "/api/v1/documents/{id}", 204);
        mockApi("put", "/api/v1/documents/{id}/contract", problem(409, "contract_changed", "Умови щойно змінено."));
        const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
        const { user } = renderDraft();

        const number = await screen.findByRole("textbox", { name: "Номер договору" });
        await user.type(number, "-А");
        await user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));

        expect(await screen.findByText("Документ збережено, але умови договору — ні. Умови щойно змінено.")).toBeInTheDocument();
        expect(number).toHaveValue("15/П-А");
        expect(sent).toHaveLength(0);
    });
});
