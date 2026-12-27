import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { FilePreviewDialogProps } from "@/shared/preview/FilePreviewDialog";
import { makeProfile, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { answerQuestion, inTurn, makeCapture, makeManagedType, makeTypeOptions, typeIds } from "@/features/documents/testing/helpers";
import { DocumentEditorPage } from "./DocumentEditorPage";
import { DocumentTypeEditorPage } from "./DocumentTypeEditorPage";

// Reading a PDF has tests of its own: here only which file opens matters.
vi.mock("@/shared/preview/FilePreviewDialog", () => ({
    /**
     * Stands in for the window that shows a file.
     * @param props The props.
     * @returns The name of the open file.
     */
    FilePreviewDialog: ({ open, fileName }: FilePreviewDialogProps) => (open ? <p>Відкрито: {fileName}</p> : null),
}));

/** The unit of the author. */
const unit: Schemas["UnitOptionDto"] = { id: "unit-1", name: "Відділ кадрів", code: "HR", isOrganization: false, depth: 1 };

/** The template of memos. */
const template: Schemas["DocumentTemplateOptionDto"] = { id: "t-1", name: "Записка про відпустку", documentTypeId: typeIds.memo };

/**
 * A draft whose file the cabinet made, with one signer.
 * @param changes What differs.
 * @returns The edit model.
 */
function draft(changes: Partial<Schemas["DocumentEditModelDto"]> = {}): Schemas["DocumentEditModelDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2026/000007",
        title: "Про відпустку",
        description: null,
        type: { id: typeIds.memo, name: "Службова записка" },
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
        file: {
            fileName: "Про відпустку.pdf",
            contentType: "application/pdf",
            size: 2048,
            sha256: "aa",
            isPdf: true,
            isTextTruncated: false,
        },
        signedBy: [],
        templateId: "t-1",
        bodyHtml: null,
        awaitsFile: false,
        revision: 1,
        ...changes,
    };
}

/**
 * Opens the editor of a new document.
 * @returns The page.
 */
function renderNew() {
    return renderPage(<DocumentEditorPage />, { path: "/documents/new" });
}

/**
 * Opens the editor of a document.
 * @param answer The document, as every reading answers it.
 * @returns The page.
 */
function renderExisting(answer: () => Schemas["DocumentEditModelDto"]) {
    mockApi("get", "/api/v1/documents/{id}/edit", () => Response.json(answer()));
    return renderPage(<DocumentEditorPage />, { path: "/documents/:id/edit", url: "/documents/doc-1/edit" });
}

beforeEach(() => {
    mockApi("post", "/api/v1/documents/readings", makeCapture());
    mockApi("get", "/api/v1/saved-routes", []);
    mockApi("get", "/api/v1/documents/author-units", [unit]);
    mockApi("get", "/api/v1/profile", makeProfile());
    mockApi("get", "/api/v1/document-types", makeTypeOptions());
    mockApi("get", "/api/v1/documents/{id}/annexes", []);
    mockApi("get", "/api/v1/document-templates", ({ query }) => Response.json(query.get("typeId") === typeIds.memo ? [template] : []));
});

describe("a document made from a template", () => {
    it("is saved as a draft, made and opened in its editor", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const composed = mockApi("post", "/api/v1/documents/{id}/composition", draft().file);
        const { user, router } = renderNew();

        await user.click(await screen.findByRole("radio", { name: "Створити з шаблону" }));
        await user.type(screen.getByRole("textbox", { name: "Назва" }), "Про відпустку");
        await user.click(screen.getByRole("button", { name: "Сформувати документ" }));
        expect(await screen.findByText("Оберіть шаблон документа.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await chooseOption(user, "Шаблон документа", "Записка про відпустку");
        await user.click(screen.getByRole("button", { name: "Сформувати документ" }));

        expect(await navigatedTo()).toBe("/documents/doc-9/edit");
        const form = created[0]?.body as FormData;
        expect(form.get("templateId")).toBe("t-1");
        expect(form.get("submit")).toBe("false");
        expect(form.has("file")).toBe(false);
        expect(form.has("bodyHtml")).toBe(false);
        expect(composed.map(({ path }) => path)).toEqual(["/api/v1/documents/doc-9/composition"]);
        expect(router.state.location.state).toMatchObject({ made: true });
    });

    it("is offered only for a type that has templates", async () => {
        const { user } = renderNew();
        expect(await screen.findByRole("radio", { name: "Створити з шаблону" })).toBeInTheDocument();

        await chooseOption(user, "Вид документа", "Наказ");

        await waitFor(() => expect(screen.queryByRole("radio", { name: "Створити з шаблону" })).not.toBeInTheDocument());
        expect(screen.getByRole("radio", { name: "Завантажити файл" })).toBeChecked();
    });

    it("is made anew after a change, shown, and only then sent", async () => {
        let current = draft();
        const updated = mockApi("put", "/api/v1/documents/{id}", ({ body }) => {
            current = draft({ title: String((body as FormData).get("title")), awaitsFile: true });
            return new Response(null, { status: 204 });
        });
        mockApi("post", "/api/v1/documents/{id}/composition", () => {
            current = { ...current, awaitsFile: false, file: { ...current.file, fileName: "Нова назва.pdf" } };
            return Response.json(current.file);
        });
        const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
        const { user } = renderExisting(() => current);

        expect(await screen.findByRole("button", { name: "Надіслати на підпис" })).toBeEnabled();
        expect(screen.queryByText(/^Відкрито: /)).not.toBeInTheDocument();
        const title = screen.getByRole("textbox", { name: "Назва" });
        await user.clear(title);
        await user.type(title, "Нова назва");
        expect(screen.queryByRole("button", { name: "Надіслати на підпис" })).not.toBeInTheDocument();
        expect(screen.getByText(/^Без останніх змін/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Сформувати документ" }));

        expect(await screen.findByText("Відкрито: Нова назва.pdf")).toBeInTheDocument();
        expect((updated[0]?.body as FormData).get("templateId")).toBe("t-1");
        expect(sent).toHaveLength(0);

        await user.click(await screen.findByRole("button", { name: "Надіслати на підпис" }));
        expect(await navigatedTo()).toBe("/documents/doc-1");
        expect(sent[0]?.body).toEqual({ status: "InSigning", revision: 1, annexRevisions: [] });
        expect(updated).toHaveLength(1);
    });

    it("says why a .docx is not shown and offers it to download", async () => {
        const file = { ...draft().file, fileName: "Про відпустку.docx", isPdf: false };
        renderExisting(() =>
            draft({ file, signature: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK", international: false } }),
        );

        expect(await screen.findByText("Файл сформовано у форматі DOCX")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Переглянути" })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити" })).toHaveAttribute("href", "/api/v1/documents/doc-1/file");
    });

    it("keeps the draft when its file cannot be made", async () => {
        mockApi("post", "/api/v1/documents", { id: "doc-9" });
        mockApi("post", "/api/v1/documents/{id}/composition", problem(503, "conversion_busy", "Зараз формується багато документів."));
        const { user } = renderNew();

        await user.click(await screen.findByRole("radio", { name: "Створити з шаблону" }));
        await chooseOption(user, "Шаблон документа", "Записка про відпустку");
        await user.type(screen.getByRole("textbox", { name: "Назва" }), "Про відпустку");
        await user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(
            await screen.findByText("Чернетку збережено, але файл документа не сформовано. Зараз формується багато документів."),
        ).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-9/edit");
    });

    it("warns that the signatures may be annulled once the document changes", async () => {
        const { user } = renderExisting(() => draft({ status: "Rejected", signedBy: ["u-1"] }));
        expect(await screen.findByText("Підпис збережеться")).toBeInTheDocument();

        await user.type(screen.getByRole("textbox", { name: "Назва" }), " на липень");

        expect(screen.getByText("Підписи може бути анульовано")).toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();
    });
});

describe("a document written in the cabinet", () => {
    it("sends the text and makes its file with the draft", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const composed = mockApi("post", "/api/v1/documents/{id}/composition", draft().file);
        const { user } = renderNew();

        await user.click(await screen.findByRole("radio", { name: "Написати текст" }));
        await user.type(screen.getByRole("textbox", { name: "Назва" }), "Про відпустку");
        await user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));
        expect(await screen.findByText("Напишіть текст документа.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await user.click(screen.getByRole("textbox", { name: "Текст документа" }));
        await user.keyboard("Прошу");
        await waitFor(() => expect(screen.getByRole("textbox", { name: "Текст документа" })).toHaveTextContent("Прошу"));
        await user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-9");
        const form = created[0]?.body as FormData;
        expect(form.get("bodyHtml")).toContain("Прошу");
        expect(form.has("templateId")).toBe(false);
        expect(composed).toHaveLength(1);
    });

    it("saves what was typed right before the press and asks before it is left behind", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const composed = mockApi("post", "/api/v1/documents/{id}/composition", draft().file);
        const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
        const { user } = renderExisting(() => draft({ templateId: null, bodyHtml: "<p>Прошу</p>" }));
        const text = await screen.findByRole("textbox", { name: "Текст документа" });
        // Opening the text is no change, although the editor may write its HTML in its own way.
        const send = screen.getByRole("button", { name: "Надіслати на підпис" });

        await user.click(text);
        await user.keyboard("абв");
        await waitFor(() => expect(text).toHaveTextContent(/абв/));
        // The form knows of the change at once, before the typing rests: the file no longer holds the text.
        expect(send).not.toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Скасувати" }));
        await answerQuestion(user, "Скасувати");
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

        await user.click(text);
        await user.keyboard("где");
        await waitFor(() => expect(text).toHaveTextContent(/где/));
        await user.click(screen.getByRole("button", { name: "Сформувати документ" }));

        await waitFor(() => expect(composed).toHaveLength(1));
        const html = String((updated[0]?.body as FormData).get("bodyHtml"));
        expect(html).toContain("абв");
        expect(html).toContain("где");
        expect(sent).toHaveLength(0);
    });

    it("keeps the text while another way to get the file is tried", async () => {
        const { user } = renderNew();
        await user.click(await screen.findByRole("radio", { name: "Написати текст" }));
        await user.click(screen.getByRole("textbox", { name: "Текст документа" }));
        await user.keyboard("Прошу");
        await waitFor(() => expect(screen.getByRole("textbox", { name: "Текст документа" })).toHaveTextContent("Прошу"));

        await user.click(screen.getByRole("radio", { name: "Завантажити файл" }));
        expect(screen.queryByRole("textbox", { name: "Текст документа" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("radio", { name: "Написати текст" }));

        expect(await screen.findByRole("textbox", { name: "Текст документа" })).toHaveTextContent("Прошу");
    });

    it("opens with its text and offers no picture, link or colour", async () => {
        renderExisting(() => draft({ templateId: null, bodyHtml: "<h1>Заява</h1><p>Прошу надати відпустку.</p>" }));

        expect(await screen.findByRole("textbox", { name: "Текст документа" })).toHaveTextContent("ЗаяваПрошу надати відпустку.");
        const toolbar = within(screen.getByRole("toolbar", { name: "Форматування тексту" }));
        expect(toolbar.queryByRole("button", { name: /Фото|Посилання|Код/ })).not.toBeInTheDocument();
    });
});

describe("the templates of a type", () => {
    /** A template with a place nothing fills in. */
    const broken: Schemas["DocumentTemplateDto"] = {
        id: "t-2",
        name: "Рахунок",
        documentTypeId: "type-1",
        fileName: "rahunok.docx",
        fileSize: 4096,
        placeholders: ["title", "sume"],
        unknownPlaceholders: ["sume"],
        isActive: true,
        uploadedAt: "2026-12-20T09:00:00Z",
        uploadedBy: "Коваленко Марія",
        canDelete: true,
    };

    /**
     * Opens the page of a type.
     * @param templates The templates, as every reading answers them.
     * @returns The page.
     */
    function renderType(templates: () => Schemas["DocumentTemplateDto"][]) {
        mockApi("get", "/api/v1/document-types/all", [makeManagedType()]);
        mockApi("get", "/api/v1/registration-journals", []);
        mockApi("get", "/api/v1/letterheads", []);
        mockApi("get", "/api/v1/document-templates/all", () => Response.json(templates()));
        mockApi("get", "/api/v1/document-templates/fields", [{ key: "title", label: "Назва документа" }]);
        return renderPage(<DocumentTypeEditorPage />, { path: "/admin/document-types/:id", url: "/admin/document-types/type-1" });
    }

    it("adds one under the name of its file and tells which places are unknown", async () => {
        let templates: Schemas["DocumentTemplateDto"][] = [];
        const created = mockApi("post", "/api/v1/document-templates", () => {
            templates = [broken];
            return Response.json({ id: "t-2" }, { status: 201 });
        });
        const { user } = renderType(() => templates);
        expect(await screen.findByText(/^Шаблонів ще немає/)).toBeInTheDocument();
        expect(await screen.findByText("{{title}}")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Додати шаблон" }));
        const dialog = await screen.findByRole("dialog", { name: "Новий шаблон" });
        await user.upload(dialog.querySelector('input[type="file"]') as HTMLInputElement, new File(["PK"], "Рахунок.docx"));
        expect(within(dialog).getByRole("textbox", { name: "Назва шаблону" })).toHaveValue("Рахунок");
        await user.click(within(dialog).getByRole("button", { name: "Зберегти шаблон" }));

        expect(await screen.findByText("Шаблон додано")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("typeId")).toBe("type-1");
        expect(form.get("name")).toBe("Рахунок");
        // happy-dom reads a file name outside ASCII of a multipart body as Latin-1: only its extension is compared.
        expect((form.get("file") as File).name).toMatch(/\.docx$/);
        expect(await screen.findByText("Невідомі поля: {{sume}}")).toBeInTheDocument();
    });

    it("shows ten templates a page and sorts them by a column", async () => {
        const { user } = renderType(() =>
            Array.from({ length: 12 }, (_, index) => ({
                ...broken,
                id: `t-${index}`,
                name: `Шаблон ${index}`,
                fileSize: 1024 * (index + 1),
                unknownPlaceholders: [],
            })),
        );

        const table = await screen.findByRole("table", { name: "Шаблони документів" });
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(within(table).getByRole("button", { name: "Розмір" }));
        await user.click(within(table).getByRole("button", { name: "Розмір" }));
        expect(within(table).getAllByRole("row")[1]).toHaveTextContent("Шаблон 11");
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table", { name: "Шаблони документів" })).getAllByRole("row")).toHaveLength(3));
    });

    it("switches one off and deletes one no document was made from", async () => {
        const updated = mockApi("put", "/api/v1/document-templates/{id}", 204);
        const removed = mockApi("delete", "/api/v1/document-templates/{id}", 204);
        const { user } = renderType(() => [broken, { ...broken, id: "t-3", name: "Акт", unknownPlaceholders: [], canDelete: false }]);

        await user.click(await screen.findByRole("button", { name: "Змінити шаблон «Рахунок»" }));
        const dialog = await screen.findByRole("dialog", { name: "Змінити шаблон" });
        await user.click(within(dialog).getByRole("checkbox", { name: /Активний/ }));
        await user.click(within(dialog).getByRole("button", { name: "Зберегти шаблон" }));
        expect(await screen.findByText("Шаблон змінено")).toBeInTheDocument();
        const form = updated[0]?.body as FormData;
        expect(form.get("isActive")).toBe("false");
        expect(form.has("file")).toBe(false);

        expect(screen.queryByRole("button", { name: "Видалити шаблон «Акт»" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Видалити шаблон «Рахунок»" }));
        await answerQuestion(user, "Видалити");
        expect(await screen.findByText("Шаблон видалено")).toBeInTheDocument();
        expect(removed.map(({ path }) => path)).toEqual(["/api/v1/document-templates/t-2"]);
    });
});
