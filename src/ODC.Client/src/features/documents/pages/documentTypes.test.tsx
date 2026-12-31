import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { answerQuestion, makeField, makeJournal, makeManagedType, makeRoute } from "@/features/documents/testing/helpers";
import { DocumentTypeEditorPage } from "./DocumentTypeEditorPage";
import { DocumentTypesPage } from "./DocumentTypesPage";

/**
 * Opens the editor of a type.
 * @param type The type.
 * @param permissions The rights of the person; all of them by default.
 * @returns The page.
 */
function renderExisting(type: Schemas["DocumentTypeDto"], permissions?: string[]) {
    mockApi("get", "/api/v1/document-types/all", [type]);
    return renderPage(<DocumentTypeEditorPage />, {
        path: "/admin/document-types/:id",
        url: `/admin/document-types/${type.id}`,
        ...(permissions ? { user: makeUser({ permissions }) } : {}),
    });
}

/**
 * Opens the editor of a new type.
 * @returns The page.
 */
function renderNew() {
    return renderPage(<DocumentTypeEditorPage />, { path: "/admin/document-types/new" });
}

/**
 * The names of the fields in the builder, in their order.
 * @returns The names.
 */
function fieldNames(): (string | null)[] {
    return [...document.querySelectorAll("[data-field] h3")].map((title) => title.textContent);
}

beforeEach(() => {
    mockApi("get", "/api/v1/registration-journals", [
        makeJournal(),
        makeJournal({ id: "j-out", code: "OUT", name: "Вихідні документи", flow: "Outgoing" }),
    ]);
    mockApi("get", "/api/v1/document-templates/all", []);
    mockApi("get", "/api/v1/letterheads", []);
    mockApi("get", "/api/v1/document-templates/fields", []);
    mockApi("get", "/api/v1/saved-routes", [
        makeRoute({ id: "r-1", name: "Базовий", isShared: true }),
        makeRoute({ id: "r-2", name: "Особистий" }),
    ]);
});

describe("DocumentTypesPage", () => {
    it("lists the types with an example of their number, their fields and state", async () => {
        const year = new Date().getFullYear();
        mockApi("get", "/api/v1/document-types/all", [
            makeManagedType({ numberTemplate: "{code}-{n}", fields: [makeField()], documentsCount: 7 }),
            makeManagedType({ id: "type-2", name: "Акт", isActive: false }),
        ]);
        renderPage(<DocumentTypesPage />, { path: "/admin/document-types" });

        const invoice = (await screen.findByRole("link", { name: /^Рахунок/ })).closest("tr") as HTMLElement;
        expect(within(invoice).getByRole("link")).toHaveAttribute("href", "/admin/document-types/type-1");
        expect(within(invoice).getByText("INVOICE-000001")).toBeInTheDocument();
        expect(within(invoice).getByText("7")).toBeInTheDocument();
        const act = screen.getByRole("link", { name: /^Акт/ }).closest("tr") as HTMLElement;
        expect(within(act).getByText("Неактивний")).toBeInTheDocument();
        expect(within(act).getByText(new RegExp(`^${year}/`))).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Новий вид" })).toHaveAttribute("href", "/admin/document-types/new");
    });

    it("shows ten types a page and sorts them by the number of their documents", async () => {
        mockApi(
            "get",
            "/api/v1/document-types/all",
            Array.from({ length: 12 }, (_, index) =>
                makeManagedType({ id: `type-${index}`, name: `Вид ${index}`, documentsCount: index * 3 }),
            ),
        );
        const { user } = renderPage(<DocumentTypesPage />, { path: "/admin/document-types" });

        const table = await screen.findByRole("table");
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(3));

        await user.click(screen.getByRole("button", { name: "Документів" }));
        await user.click(screen.getByRole("button", { name: "Документів" }));
        expect(screen.getByRole("columnheader", { name: /^Документів/ })).toHaveAttribute("aria-sort", "descending");
        const rows = within(screen.getByRole("table")).getAllByRole("row");
        expect(rows).toHaveLength(11);
        expect(rows[1]).toHaveTextContent("Вид 11");
    });

    it("opens a type by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/document-types/all", [makeManagedType({ numberTemplate: "{code}-{n}" })]);
        const { user } = renderPage(<DocumentTypesPage />, { path: "/admin/document-types" });

        await user.click(await screen.findByText("INVOICE-000001"));
        expect(await navigatedTo()).toBe("/admin/document-types/type-1");
    });
});

describe("DocumentTypeEditorPage", () => {
    it("creates a type with its fields, number and default route", async () => {
        const created = mockApi("post", "/api/v1/document-types", { id: "type-9" });
        const { user } = renderNew();

        await user.type(await screen.findByRole("textbox", { name: "Назва" }), "Рахунок");
        await user.type(screen.getByRole("textbox", { name: "Код" }), "INVOICE");
        await chooseOption(user, "Маршрут за замовчуванням", "Базовий");
        const template = screen.getByRole("textbox", { name: "Шаблон номера" });
        await user.clear(template);
        await user.type(template, "{{code}/{{n}");
        expect(screen.getByText("INVOICE/000001")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Додати поле" }));
        await user.type(screen.getByRole("textbox", { name: "Назва поля" }), "Різновид");
        await chooseOption(user, "Тип поля", "Вибір зі списку");
        await user.type(screen.getByRole("textbox", { name: "Варіанти" }), "Разовий{Enter}Рамковий");
        await user.click(screen.getByRole("checkbox", { name: /Обов'язкове/ }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/admin/document-types");
        expect(created[0]?.body).toEqual({
            code: "INVOICE",
            name: "Рахунок",
            description: null,
            sortOrder: 200,
            isActive: true,
            isContract: false,
            requiresSignedResolutions: false,
            numberTemplate: "{code}/{n}",
            hasOwnNumbers: false,
            numberedAt: "OnCreation",
            journalId: null,
            defaultRouteId: "r-1",
            fields: [
                {
                    key: "riznovyd",
                    label: "Різновид",
                    kind: "Choice",
                    isRequired: true,
                    maxLength: null,
                    options: ["Разовий", "Рамковий"],
                    meaning: null,
                },
            ],
            letterhead: null,
            signs: null,
        });
    });

    it("changes the built-in signs of a type and gives a field its meaning", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(
            makeManagedType({
                fields: [makeField({ key: "amount", label: "Сума", kind: "Number" })],
                defaultSigns: [{ text: "рахунок", place: "Title", weight: 3 }],
            }),
        );

        expect(await screen.findByText("«рахунок»")).toBeInTheDocument();
        await chooseOption(user, "Що шукати у файлі", "Сума");
        await user.click(screen.getByRole("button", { name: "Змінити ознаки" }));
        const words = screen.getByRole("textbox", { name: "Слова в документі" });
        await user.clear(words);
        await user.type(words, "рахунок на оплату");
        await chooseOption(user, "Де шукати", "Будь-де");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        const body = saved[0]?.body as Schemas["DocumentTypeRequestDto"];
        expect(body.signs).toEqual([{ text: "рахунок на оплату", place: "Anywhere", weight: 3 }]);
        expect(body.fields?.[0]?.meaning).toBe("Amount");
        expect(body).toMatchObject({ revision: "1" });
    });

    it("sends the own signs back untouched and may return to the built-in ones", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(
            makeManagedType({
                signs: [{ text: "акт", place: "Title", weight: 2 }],
                defaultSigns: [{ text: "рахунок", place: "Title", weight: 3 }],
            }),
        );

        await user.click(await screen.findByRole("button", { name: "Повернути вбудовані" }));
        expect(screen.getByText("«рахунок»")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        expect((saved[0]?.body as Schemas["DocumentTypeRequestDto"]).signs).toBeNull();
    });

    it("numbers a type at the registration in a journal, never in one of incoming documents", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(makeManagedType());

        await screen.findByRole("textbox", { name: "Назва" });
        expect(screen.queryByRole("combobox", { name: "Журнал реєстрації" })).not.toBeInTheDocument();
        await chooseOption(user, "Номер присвоюється", "Під час реєстрації в журналі");
        await chooseOption(user, "Журнал реєстрації", /Вихідні документи/);
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        expect(saved[0]?.body).toMatchObject({ numberedAt: "OnRegistration", journalId: "j-out" });
    });

    it("says what is wrong with the template and the fields and saves nothing", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(makeManagedType());

        const template = await screen.findByRole("textbox", { name: "Шаблон номера" });
        await user.clear(template);
        await user.type(template, "{{yyyy}");
        expect(screen.getByText("Шаблон має містити позначку {n} рівно один раз.")).toBeInTheDocument();
        await user.type(template, "/{{n}");
        await user.click(screen.getByRole("button", { name: "Додати поле" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть назву поля.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: "Назва поля" })).toHaveFocus());
        expect(saved).toHaveLength(0);
    });

    it("moves the fields with the keyboard, keeps the focus and tells the new place", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(
            makeManagedType({
                fields: [
                    makeField(),
                    makeField({ key: "sum", label: "Сума", kind: "Number" }),
                    makeField({ key: "note", label: "Примітка" }),
                ],
            }),
        );

        const down = await screen.findByRole("button", { name: "Перемістити нижче: Контрагент" });
        down.focus();
        await user.keyboard("{Enter}");
        expect(fieldNames()).toEqual(["Сума", "Контрагент", "Примітка"]);
        expect(screen.getByText("Контрагент: місце 2 з 3")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Перемістити нижче: Контрагент" })).toHaveFocus());

        await user.keyboard("{Enter}");
        expect(fieldNames()).toEqual(["Сума", "Примітка", "Контрагент"]);
        // At the end of the list the button that moves it back takes the focus.
        await waitFor(() => expect(screen.getByRole("button", { name: "Перемістити вище: Контрагент" })).toHaveFocus());

        await user.click(screen.getByRole("button", { name: "Прибрати поле: Примітка" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        const { fields } = saved[0]?.body as Schemas["DocumentTypeRequestDto"];
        expect(fields?.map(({ key }) => key)).toEqual(["sum", "partner"]);
    });

    it("keeps the name and the code of a built-in type and does not offer to delete it", async () => {
        renderExisting(makeManagedType({ isBuiltIn: true, canDelete: false }));

        expect(await screen.findByRole("textbox", { name: "Назва" })).toHaveAttribute("readonly");
        expect(screen.getByRole("textbox", { name: "Код" })).toHaveAttribute("readonly");
        expect(screen.queryByRole("button", { name: "Видалити вид" })).not.toBeInTheDocument();
        expect(screen.getByText(/Вбудований вид не видаляють/)).toBeInTheDocument();
    });

    it("keeps the default route as it is for whoever may not read the routes", async () => {
        const saved = mockApi("put", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(makeManagedType({ defaultRouteId: "r-1" }), [Permissions.documentsTypes]);

        expect(await screen.findByRole("combobox", { name: "Маршрут за замовчуванням" })).toBeDisabled();
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид документа збережено")).toBeInTheDocument();
        expect(saved[0]?.body).toMatchObject({ defaultRouteId: "r-1" });
    });

    it("deletes a type no document has, once it is confirmed", async () => {
        const removed = mockApi("delete", "/api/v1/document-types/{id}", 204);
        const { user } = renderExisting(makeManagedType());

        await user.click(await screen.findByRole("button", { name: "Видалити вид" }));
        await answerQuestion(user, "Видалити");

        expect(await screen.findByText("Вид документа видалено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/admin/document-types");
        expect(removed).toHaveLength(1);
    });

    it("does not delete a type documents have, and says why", async () => {
        renderExisting(makeManagedType({ documentsCount: 3, canDelete: false }));

        expect(await screen.findByRole("button", { name: "Видалити вид" })).toBeDisabled();
        expect(screen.getByText(/Цей вид мають документи/)).toBeInTheDocument();
    });

    it("stays on the form when the save is refused", async () => {
        mockApi("put", "/api/v1/document-types/{id}", () => problem(409, "document_type_taken", "Вид із такою назвою вже є."));
        const { user } = renderExisting(makeManagedType());

        await user.click(await screen.findByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вид із такою назвою вже є.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Назва" })).toHaveValue("Рахунок");
    });

    it("says that a type is gone", async () => {
        mockApi("get", "/api/v1/document-types/all", []);
        renderPage(<DocumentTypeEditorPage />, { path: "/admin/document-types/:id", url: "/admin/document-types/type-1" });

        expect(await screen.findByText("Вид документа не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До видів документів" })).toHaveAttribute("href", "/admin/document-types");
    });
});
