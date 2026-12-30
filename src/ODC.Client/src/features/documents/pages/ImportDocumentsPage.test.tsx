import { act, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { authContextQuery, Permissions } from "@/shared/session/session";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem, type RecordedRequest } from "@/test/server";
import { chooseOption, optionsOf } from "@/test/signing";
import { makeField, makeTypeOption, makeTypeOptions, typeIds } from "@/features/documents/testing/helpers";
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

/**
 * Answers types with own fields: a contract with a required subject and a sum, an act with the subject alone.
 */
function mockTypes(): void {
    const subject = makeField({ key: "subject", label: "Предмет", isRequired: true });
    mockApi("get", "/api/v1/document-types", [
        makeTypeOption(typeIds.contract, "Договір", { fields: [subject, makeField({ key: "sum", label: "Сума", kind: "Number" })] }),
        makeTypeOption(typeIds.act, "Акт", { fields: [subject] }),
    ]);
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

    it("sends the counterparties and the values of the type's own fields", async () => {
        mockTypes();
        mockApi("get", "/api/v1/counterparties/options", [
            { id: "cp-1", kind: "LegalEntity", name: "ТОВ «Приклад»", shortName: null, code: "12345678" },
        ]);
        const calls = mockApi("post", "/api/v1/document-imports", { isCommitted: false, accepted: 1, refused: 0, files: [makeLine()] });
        const { user } = await renderWith("contract.pdf");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));
        await screen.findByText("Можна імпортувати: 1");

        await chooseOption(user, "Вид документа", "Договір");
        await user.type(screen.getByLabelText(/^Предмет/), "Оренда");
        await user.type(screen.getByRole("searchbox", { name: "Контрагенти" }), "При");
        await user.click(await screen.findByRole("button", { name: /ТОВ «Приклад»/ }));
        expect(await screen.findByRole("button", { name: "Прибрати контрагента: ТОВ «Приклад»" })).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Імпортувати (1)" }));

        await waitFor(() => expect(calls).toHaveLength(2));
        const form = formOf(calls[1]);
        expect([
            form.get("commit"),
            form.get("items[0].typeId"),
            form.get("items[0].fields[0].key"),
            form.get("items[0].fields[0].value"),
        ]).toEqual(["true", typeIds.contract, "subject", "Оренда"]);
        expect(form.getAll("items[0].counterpartyIds")).toEqual(["cp-1"]);
    });

    it("keeps the import back while a required field is empty, but not another check", async () => {
        mockTypes();
        const calls = mockApi("post", "/api/v1/document-imports", { isCommitted: false, accepted: 1, refused: 0, files: [makeLine()] });
        const { user } = await renderWith("contract.pdf");
        await chooseOption(user, "Вид для всіх документів", "Договір");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        const reason = "Перед імпортом виправте поля, позначені помилкою. Файли: contract.pdf";
        expect(await screen.findByText(reason)).toBeInTheDocument();
        expect(screen.getByText("Заповніть це поле.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Імпортувати (1)" })).toBeDisabled();

        // A half-typed number would have the server refuse every file: the check leaves it out.
        await user.type(screen.getByLabelText(/^Сума/), "12-");
        await user.click(screen.getByRole("button", { name: "Перевірити ще раз" }));
        await waitFor(() => expect(calls).toHaveLength(2));
        expect(formOf(calls[1]).get("items[0].fields[0].key")).toBeNull();

        await user.clear(screen.getByLabelText(/^Сума/));
        await user.type(screen.getByLabelText(/^Предмет/), "Оренда");
        await waitFor(() => expect(screen.getByRole("button", { name: "Імпортувати (1)" })).toBeEnabled());
        expect(screen.queryByText(reason)).not.toBeInTheDocument();
    });

    it("forgets the values of the former type, but not of a field both types have", async () => {
        mockTypes();
        mockApi("post", "/api/v1/document-imports", { isCommitted: false, accepted: 1, refused: 0, files: [makeLine()] });
        const { user } = await renderWith("contract.pdf");
        await chooseOption(user, "Вид для всіх документів", "Договір");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));
        await user.type(await screen.findByLabelText(/^Предмет/), "Оренда");
        await user.type(screen.getByLabelText(/^Сума/), "100");

        await chooseOption(user, "Вид для всіх документів", "Акт");
        expect(screen.getByLabelText(/^Предмет/)).toHaveValue("Оренда");
        expect(screen.queryByLabelText(/^Сума/)).not.toBeInTheDocument();

        await chooseOption(user, "Вид документа", "Договір");
        expect(screen.getByLabelText(/^Предмет/)).toHaveValue("Оренда");
        expect(screen.getByLabelText(/^Сума/)).toHaveValue("");
    });

    it("offers no counterparties to somebody who may not look for them", async () => {
        mockApi("post", "/api/v1/document-imports", { isCommitted: false, accepted: 1, refused: 0, files: [makeLine()] });
        const { user, queryClient } = await renderWith("contract.pdf");
        act(() => {
            queryClient.setQueryData(
                authContextQuery.queryKey,
                makeAuthContext(makeUser({ permissions: [Permissions.documentsView, Permissions.documentsImport] })),
            );
        });
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));

        expect(await screen.findByLabelText("Назва")).toBeInTheDocument();
        expect(screen.queryByRole("searchbox", { name: "Контрагенти" })).not.toBeInTheDocument();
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

    it("keeps the files when the import itself failed, then starts anew after a right one", async () => {
        let isDown = true;
        mockApi("post", "/api/v1/document-imports", (request) => {
            const commit = (request.body as FormData).get("commit") === "true";
            if (commit && isDown) {
                return problem(503, "signing_busy", "Забагато перевірок одночасно.");
            }

            return Response.json({
                isCommitted: commit,
                accepted: 1,
                refused: 0,
                files: [makeLine(commit ? { documentId: "doc-9", registrationNumber: "2026/000009" } : {})],
            });
        });
        const { user } = await renderWith("contract.pdf");
        await user.click(screen.getByRole("button", { name: "Перевірити файли" }));
        await user.click(await screen.findByRole("button", { name: "Імпортувати (1)" }));
        expect(await screen.findByText("Забагато перевірок одночасно.")).toBeInTheDocument();

        isDown = false;
        await user.click(screen.getByRole("button", { name: "Імпортувати (1)" }));
        await screen.findByRole("link", { name: "Відкрити документ № 2026/000009" });
        await user.click(screen.getByRole("button", { name: "Імпортувати інші файли" }));

        expect(screen.queryByRole("list", { name: "Документи для імпорту" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити файли" })).toBeDisabled();
    });

    it("takes a pair apart by hand and a file off the list", async () => {
        const { user } = await renderWith("act.docx", "act.docx.p7s", "contract.pdf");
        const files = within(screen.getByRole("list", { name: "Документи для імпорту" }));
        expect(files.getAllByRole("button", { name: /Прибрати файл/ })).toHaveLength(2);

        await user.click(files.getAllByRole("button", { name: /Прибрати файл/ }).at(-1) as HTMLElement);

        expect(files.getAllByRole("button", { name: /Прибрати файл/ })).toHaveLength(1);
        const before = await optionsOf(user, "Оригінал");
        await chooseOption(user, "Оригінал", before[0] as string);
        expect(files.getAllByRole("button", { name: /Прибрати файл/ })).toHaveLength(2);
    });
});
