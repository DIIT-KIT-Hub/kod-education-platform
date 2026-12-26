import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem, type RecordedRequest } from "@/test/server";
import { optionsOf } from "@/test/signing";
import { makeTypeOptions } from "@/features/documents/testing/helpers";
import { ImportDocumentsPage } from "./ImportDocumentsPage";

/**
 * A signature the server found.
 * @param changes What differs.
 * @returns The signature.
 */
function makeSignature(changes: Partial<Schemas["ImportedSignatureDto"]> = {}): Schemas["ImportedSignatureDto"] {
    return {
        signerName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
        organization: null,
        taxId: "******5555",
        issuer: "КНЕДП ДПС",
        serialNumber: "58E2D9E7F900DD6E",
        validFrom: "2026-01-01T00:00:00Z",
        validTo: "2027-01-01T00:00:00Z",
        isSeal: false,
        level: "B-LT",
        signedAt: "2026-11-03T10:00:00Z",
        timeSource: "TimeStamp",
        verdict: "Valid",
        reason: "None",
        ...changes,
    };
}

/**
 * What the server says of a file.
 * @param changes What differs.
 * @returns The line.
 */
function makeLine(changes: Partial<Schemas["ImportedFileDto"]> = {}): Schemas["ImportedFileDto"] {
    return {
        file: 0,
        fileName: "contract.pdf",
        original: null,
        errorCode: null,
        error: null,
        format: "PAdES",
        contents: [{ fileName: "contract.pdf", size: 1, isViewable: true }],
        signatures: [makeSignature()],
        documentId: null,
        registrationNumber: null,
        ...changes,
    };
}

/** A file the server refuses. */
const refusedLine = makeLine({
    file: 1,
    fileName: "plain.pdf",
    errorCode: "import_no_signatures",
    error: "У файлі немає підписів.",
    signatures: [],
});

/**
 * Renders the page and adds files.
 * @param names The names of the files.
 * @returns The rendered page.
 */
async function renderWith(...names: string[]) {
    const rendered = renderPage(<ImportDocumentsPage />, { path: "/documents/import", url: "/documents/import" });
    const input = rendered.container.querySelector<HTMLInputElement>("input[type=file]");
    expect(input).not.toBeNull();
    await rendered.user.upload(
        input as HTMLInputElement,
        names.map((name) => new File(["x"], name)),
    );
    // The only unit is chosen by itself.
    await waitFor(() => expect(screen.getByRole("button", { name: "Перевірити файли" })).toBeEnabled());
    return rendered;
}

/**
 * The form of a request.
 * @param call The request.
 * @returns Its fields.
 */
function formOf(call: RecordedRequest | undefined): FormData {
    expect(call?.body).toBeInstanceOf(FormData);
    return call?.body as FormData;
}

beforeEach(() => {
    mockApi("get", "/api/v1/documents/author-units", [{ id: "unit-1", name: "Канцелярія", code: "A", isOrganization: true, depth: 0 }]);
    mockApi("get", "/api/v1/document-types", makeTypeOptions());
});

describe("ImportDocumentsPage", () => {
    it("pairs a separate signature with its original and sends both for a check", async () => {
        const calls = mockApi("post", "/api/v1/document-imports", {
            isCommitted: false,
            accepted: 1,
            refused: 0,
            files: [makeLine({ fileName: "act.docx.p7s", original: 1 })],
        });
        const { user } = await renderWith("act.docx", "act.docx.p7s");
        expect(
            within(screen.getByRole("list", { name: "Документи для імпорту" })).getAllByRole("button", { name: /Прибрати файл/ }),
        ).toHaveLength(1);
        expect(await optionsOf(user, "Оригінал")).toContain("act.docx");

        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        expect(await screen.findByText("Можна імпортувати: 1")).toBeInTheDocument();
        const form = formOf(calls[0]);
        expect([form.get("commit"), form.get("organizationUnitId"), form.get("items[0].file"), form.get("items[0].original")]).toEqual([
            "false",
            "unit-1",
            "0",
            "1",
        ]);
        expect(form.getAll("files").map((sent) => (sent as File).name)).toEqual(["act.docx.p7s", "act.docx"]);
    });

    it("shows the verdicts and imports only the accepted files", async () => {
        const calls = mockApi("post", "/api/v1/document-imports", (request) => {
            const commit = (request.body as FormData).get("commit") === "true";
            return Response.json(
                commit
                    ? {
                          isCommitted: true,
                          accepted: 1,
                          refused: 0,
                          files: [makeLine({ documentId: "doc-9", registrationNumber: "2026/000009" })],
                      }
                    : { isCommitted: false, accepted: 1, refused: 1, files: [makeLine(), refusedLine] },
            );
        });
        const { user } = await renderWith("contract.pdf", "plain.pdf");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        expect(await screen.findByText("Відхилено файлів: 1")).toBeInTheDocument();
        expect(screen.getByText("Дійсний")).toBeInTheDocument();
        expect(screen.getByText("Цей файл не буде імпортовано")).toBeInTheDocument();
        expect(screen.getByText("У файлі немає підписів.")).toBeInTheDocument();

        const title = screen.getByLabelText("Назва");
        await user.clear(title);
        await user.type(title, "Договір");
        await user.click(screen.getByRole("button", { name: "Імпортувати (1)" }));

        expect(await screen.findByRole("link", { name: "Відкрити документ № 2026/000009" })).toHaveAttribute("href", "/documents/doc-9");
        const form = formOf(calls[1]);
        expect([form.get("commit"), form.get("items[0].title")]).toEqual(["true", "Договір"]);
        expect(form.getAll("files").map((sent) => (sent as File).name)).toEqual(["contract.pdf"]);
        expect(screen.queryByRole("button", { name: /Імпортувати \(/ })).not.toBeInTheDocument();
    });

    it("offers no import when every file is refused", async () => {
        mockApi("post", "/api/v1/document-imports", { isCommitted: false, accepted: 0, refused: 1, files: [refusedLine] });
        const { user } = await renderWith("plain.pdf");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        expect(await screen.findByText("Можна імпортувати: 0")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /Імпортувати/ })).not.toBeInTheDocument();
    });

    it("says why a check failed and lets the person try again", async () => {
        mockApi("post", "/api/v1/document-imports", () => problem(503, "import_busy", "Сервер зараз перевіряє інші файли."));
        const { user } = await renderWith("contract.pdf");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        expect(await screen.findByText(/Сервер зараз перевіряє інші файли/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити файли" })).toBeEnabled();
    });

    it("asks before the chosen files are left behind", async () => {
        const { user } = await renderWith("contract.pdf");

        await user.click(screen.getByRole("link", { name: "Документи" }));

        const question = (await screen.findByRole("heading", { name: "Вийти без збереження?" })).closest("dialog") as HTMLElement;
        await user.click(within(question).getByRole("button", { name: "Вийти без збереження" }));
        expect(await navigatedTo()).toBe("/documents");
    });

    it("takes no more files than one import may have", async () => {
        const { container, user } = await renderWith("contract.pdf");
        await user.upload(
            container.querySelector("input[type=file]") as HTMLInputElement,
            Array.from({ length: 20 }, (_, index) => new File(["x"], `${index}.pdf`)),
        );

        expect(await screen.findByText(/не більше 20 файлів/)).toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: /Прибрати файл/ })).toHaveLength(1);
    });
});
