import { screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { PdfDialogProps } from "@/shared/pdf/PdfDialog";
import type { Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { answerQuestion, makeLetterhead, makeManagedType } from "@/features/documents/testing/helpers";
import { DocumentTypeEditorPage } from "./DocumentTypeEditorPage";
import { LetterheadEditorPage } from "./LetterheadEditorPage";
import { LetterheadsPage } from "./LetterheadsPage";

// Reading a PDF has tests of its own: here only that the sample opens and where it is downloaded from matter.
vi.mock("@/shared/pdf/PdfDialog", () => ({
    /**
     * Stands in for the window that shows a PDF.
     * @param props The props.
     * @returns The address of the open file with the button that closes it.
     */
    PdfDialog: ({ open, downloadUrl, onClose }: PdfDialogProps) =>
        open ? (
            <button type="button" onClick={onClose}>
                Відкрито: {downloadUrl}
            </button>
        ) : null,
}));

/** A letterhead for letters with everything filled in. */
const letter = makeLetterhead({
    id: "head-2",
    name: "Бланк листа",
    kind: "Letter",
    layout: "Cornered",
    address: "вул. Прикладна, 1",
    phone: "000 00 00",
    email: "office@example.com",
    website: "example.com",
});

/**
 * Opens the editor of a letterhead.
 * @param letterhead The letterhead.
 * @returns The page.
 */
function renderExisting(letterhead: Schemas["LetterheadDto"]) {
    mockApi("get", "/api/v1/letterheads", [letterhead]);
    return renderPage(<LetterheadEditorPage />, {
        path: "/admin/document-types/letterheads/:id",
        url: `/admin/document-types/letterheads/${letterhead.id}`,
    });
}

/**
 * Opens the editor of a new letterhead.
 * @returns The page.
 */
function renderNew() {
    return renderPage(<LetterheadEditorPage />, { path: "/admin/document-types/letterheads/new" });
}

describe("LetterheadsPage", () => {
    it("lists the letterheads with their purpose, the types that use them and their state", async () => {
        mockApi("get", "/api/v1/letterheads", [makeLetterhead({ typeNames: ["Наказ", "Акт"] }), { ...letter, isActive: false }]);
        renderPage(<LetterheadsPage />, { path: "/admin/document-types/letterheads" });

        const general = (await screen.findByRole("link", { name: "Загальний бланк" })).closest("tr") as HTMLElement;
        expect(within(general).getByRole("link")).toHaveAttribute("href", "/admin/document-types/letterheads/head-1");
        expect(within(general).getByText("Наказ, Акт")).toBeInTheDocument();
        expect(within(general).getByText("По центру")).toBeInTheDocument();
        const second = screen.getByRole("link", { name: "Бланк листа" }).closest("tr") as HTMLElement;
        expect(within(second).getByText("Для листів")).toBeInTheDocument();
        expect(within(second).getByText("Неактивний")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Новий бланк" })).toHaveAttribute("href", "/admin/document-types/letterheads/new");
    });

    it("shows ten letterheads a page and sorts them by a column", async () => {
        mockApi(
            "get",
            "/api/v1/letterheads",
            Array.from({ length: 12 }, (_, index) => makeLetterhead({ id: `head-${index}`, name: `Бланк ${index}` })),
        );
        const { user } = renderPage(<LetterheadsPage />, { path: "/admin/document-types/letterheads" });

        const table = await screen.findByRole("table");
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(3));

        await user.click(screen.getByRole("button", { name: "Бланк" }));
        await user.click(screen.getByRole("button", { name: "Бланк" }));
        expect(screen.getByRole("columnheader", { name: /^Бланк/ })).toHaveAttribute("aria-sort", "descending");
        const rows = within(screen.getByRole("table")).getAllByRole("row");
        expect(rows).toHaveLength(11);
        expect(rows[1]).toHaveTextContent("Бланк 11");
    });

    it("opens a letterhead by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/letterheads", [makeLetterhead()]);
        const { user } = renderPage(<LetterheadsPage />, { path: "/admin/document-types/letterheads" });

        await user.click(await screen.findByText("По центру"));
        expect(await navigatedTo()).toBe("/admin/document-types/letterheads/head-1");
    });

    it("says that there are none yet", async () => {
        mockApi("get", "/api/v1/letterheads", []);
        renderPage(<LetterheadsPage />, { path: "/admin/document-types/letterheads" });

        expect(await screen.findByText("Бланків ще немає")).toBeInTheDocument();
    });
});

describe("LetterheadEditorPage", () => {
    beforeEach(() => {
        vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:sample");
        vi.spyOn(URL, "revokeObjectURL").mockReturnValue(undefined);
    });

    afterEach(() => {
        vi.restoreAllMocks();
    });

    it("creates a letterhead for letters with the address and the contacts", async () => {
        const created = mockApi("post", "/api/v1/letterheads", { id: "head-9" });
        const { user } = renderNew();

        await user.type(await screen.findByRole("textbox", { name: "Назва" }), "Бланк листа");
        expect(screen.queryByRole("textbox", { name: "Поштова адреса" })).not.toBeInTheDocument();
        await chooseOption(user, "Призначення", "Для листів");
        await chooseOption(user, "Розміщення реквізитів", "У лівому куті");
        await user.type(screen.getByRole("textbox", { name: "Повна назва організації" }), "Назва організації");
        await user.click(screen.getByRole("checkbox", { name: /Друкувати підрозділ документа/ }));
        expect(screen.queryByRole("textbox", { name: "Структурний підрозділ" })).not.toBeInTheDocument();
        await user.type(screen.getByRole("textbox", { name: "Поштова адреса" }), "вул. Прикладна, 1");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Бланк збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/admin/document-types/letterheads");
        expect(created[0]?.body).toEqual({
            name: "Бланк листа",
            kind: "Letter",
            layout: "Cornered",
            isActive: true,
            higherBody: null,
            fullName: "Назва організації",
            shortName: null,
            usesDocumentUnit: true,
            unit: null,
            kindName: null,
            address: "вул. Прикладна, 1",
            phone: null,
            email: null,
            website: null,
        });
    });

    it("asks for the name, and for the kind of document of a letterhead made for one", async () => {
        const created = mockApi("post", "/api/v1/letterheads", { id: "head-9" });
        const { user } = renderNew();

        await screen.findByRole("textbox", { name: "Назва" });
        await chooseOption(user, "Призначення", "Для одного виду документа");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть назву.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть назву виду документа.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("puts a taken name under its field and stays on the form", async () => {
        const saved = mockApi("put", "/api/v1/letterheads/{id}", () => problem(409, "letterhead_taken", "Бланк із такою назвою вже є."));
        const { user } = renderExisting(letter);

        const name = await screen.findByRole("textbox", { name: "Назва" });
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Бланк із такою назвою вже є.")).toBeInTheDocument();
        await waitFor(() => expect(name).toHaveFocus());
        expect(saved[0]?.body).toMatchObject({ revision: "1" });
    });

    it("shows a sample of what is typed without saving it, and lets the file go when the window closes", async () => {
        const made = mockApi("post", "/api/v1/letterheads/preview", () => file("sample.pdf"));
        const { user } = renderNew();

        await user.type(await screen.findByRole("textbox", { name: "Установа вищого рівня" }), "УСТАНОВА");
        await user.click(screen.getByRole("button", { name: "Переглянути зразок" }));

        const window = await screen.findByRole("button", { name: "Відкрито: blob:sample" });
        expect(made[0]?.body).toMatchObject({ name: "Новий бланк", kind: "General", higherBody: "УСТАНОВА" });
        await user.click(window);
        await waitFor(() => expect(URL.revokeObjectURL).toHaveBeenCalledWith("blob:sample"));
    });

    it("tells why the sample was not made", async () => {
        mockApi("post", "/api/v1/letterheads/preview", () => problem(503, "conversion_busy", "Сервер зайнятий."));
        const { user } = renderExisting(letter);

        await user.click(await screen.findByRole("button", { name: "Переглянути зразок" }));

        expect(await screen.findByText(/Сервер зайнятий/)).toBeInTheDocument();
        expect(screen.queryByText(/Відкрито/)).not.toBeInTheDocument();
    });

    it("deletes a letterhead no type uses, once it is confirmed", async () => {
        const removed = mockApi("delete", "/api/v1/letterheads/{id}", 204);
        const { user } = renderExisting(letter);

        await user.click(await screen.findByRole("button", { name: "Видалити бланк" }));
        await answerQuestion(user, "Видалити");

        expect(await screen.findByText("Бланк видалено")).toBeInTheDocument();
        expect(removed).toHaveLength(1);
    });

    it("does not delete a letterhead a type uses, and names the types", async () => {
        renderExisting(makeLetterhead({ typeNames: ["Наказ"] }));

        expect(await screen.findByRole("button", { name: "Видалити бланк" })).toBeDisabled();
        expect(screen.getByText(/Бланк обрано для видів: Наказ/)).toBeInTheDocument();
    });

    it("says that a letterhead is gone", async () => {
        mockApi("get", "/api/v1/letterheads", []);
        renderPage(<LetterheadEditorPage />, {
            path: "/admin/document-types/letterheads/:id",
            url: "/admin/document-types/letterheads/head-1",
        });

        expect(await screen.findByText("Бланк не знайдено")).toBeInTheDocument();
    });
});

describe("the letterhead of a type", () => {
    beforeEach(() => {
        mockApi("get", "/api/v1/registration-journals", []);
        mockApi("get", "/api/v1/document-templates/all", []);
        mockApi("get", "/api/v1/document-templates/fields", []);
        mockApi("get", "/api/v1/saved-routes", []);
        mockApi("get", "/api/v1/letterheads", [
            makeLetterhead(),
            letter,
            makeLetterhead({ id: "head-3", name: "Старий", isActive: false }),
        ]);
    });

    /**
     * Opens the editor of a type.
     * @param type The type.
     * @returns The page.
     */
    function renderType(type: Schemas["DocumentTypeDto"]) {
        mockApi("get", "/api/v1/document-types/all", [type]);
        return renderPage(<DocumentTypeEditorPage />, {
            path: "/admin/document-types/:id",
            url: `/admin/document-types/${type.id}`,
        });
    }

    it("begins with the usual details of a letter and sends what was changed", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderType(makeManagedType());

        const choice = await screen.findByRole("combobox", { name: "Бланк для документів із редактора" });
        await waitFor(() => expect(choice).toBeEnabled());
        await user.click(choice);
        expect(await screen.findByRole("option", { name: "Бланк листа" })).toBeInTheDocument();
        expect(screen.queryByRole("option", { name: "Старий" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("option", { name: "Бланк листа" }));
        expect(screen.queryByRole("textbox", { name: "Місце складання" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("checkbox", { name: /Виконавець/ }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        expect(saved[0]?.body).toMatchObject({
            letterhead: {
                letterheadId: "head-2",
                kindName: null,
                place: null,
                hasRegistration: true,
                hasHeading: true,
                hasAddressee: true,
                hasReference: true,
                hasSignature: true,
                hasExecutor: false,
            },
        });
    });

    it("adds an own field the letterhead reads by its key", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderType(
            makeManagedType({
                letterhead: {
                    letterheadId: "head-1",
                    kindName: "НАКАЗ",
                    place: "Місто",
                    hasRegistration: true,
                    hasHeading: true,
                    hasAddressee: true,
                    hasReference: false,
                    hasSignature: true,
                    hasExecutor: false,
                },
            }),
        );

        const fields = await screen.findByRole("group", { name: "Поля для бланка" });
        expect(within(fields).queryByRole("button", { name: "Телефон виконавця" })).not.toBeInTheDocument();
        await user.click(within(fields).getByRole("button", { name: "Адресат" }));
        expect(within(fields).queryByRole("button", { name: "Адресат" })).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Назва поля" })).toHaveFocus();
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        const body = saved[0]?.body as Schemas["DocumentTypeRequestDto"];
        expect(body.fields).toEqual([
            { key: "addressee", label: "Адресат", kind: "Multiline", isRequired: false, maxLength: null, options: [], meaning: null },
        ]);
        expect(body.letterhead).toMatchObject({ kindName: "НАКАЗ", place: "Місто" });
    });
});
