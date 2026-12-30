import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import {
    answerConfirm,
    clearToastsAfterEach,
    findToast,
    ids,
    leaveFor,
    makeUnitType,
    makeUnitTypes,
    toastTone,
    userWith,
} from "@/features/admin/testing/helpers";
import { UnitTypeEditorPage } from "./UnitTypeEditorPage";
import { UnitTypesPage } from "./UnitTypesPage";

clearToastsAfterEach();

/** An administrator of one organization (structure rights, no cabinet-wide rights). */
const organizationAdmin = userWith(Permissions.structureView, Permissions.structureManage);

describe("UnitTypesPage", () => {
    it("lists the types with their level and use, editable for a cabinet-wide administrator", async () => {
        mockApi("get", "/api/v1/unit-types", makeUnitTypes());
        renderPage(<UnitTypesPage />, { path: "/admin/unit-types" });

        const department = (await screen.findByRole("link", { name: /^Кафедра/ })).closest("tr") as HTMLElement;
        expect(within(department).getByText("Підрозділ")).toBeInTheDocument();
        expect(within(department).getByText("4")).toBeInTheDocument();
        expect(within(department).getAllByRole("link")).toHaveLength(1);
        expect(within(department).getByRole("link")).toHaveAttribute("href", `/admin/unit-types/${ids.departmentType}`);
        expect(screen.getByRole("link", { name: "Організації та підрозділи" })).toHaveAttribute("href", "/admin/units");
        const organization = screen.getByRole("link", { name: /^Заклад/ }).closest("tr") as HTMLElement;
        expect(within(organization).getByText("Організація")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Новий тип" })).toHaveAttribute("href", "/admin/unit-types/new");
    });

    it("opens a type by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/unit-types", makeUnitTypes());
        const page = renderPage(<UnitTypesPage />, { path: "/admin/unit-types" });

        const department = (await screen.findByRole("link", { name: /^Кафедра/ })).closest("tr") as HTMLElement;
        await page.user.click(within(department).getByText("Підрозділ"));

        expect(await navigatedTo()).toBe(`/admin/unit-types/${ids.departmentType}`);
    });

    it("sorts the types by their use", async () => {
        mockApi("get", "/api/v1/unit-types", [
            makeUnitType({ id: "t-1", name: "Відділ", unitCount: 2 }),
            makeUnitType({ id: "t-2", name: "Кафедра", unitCount: 7 }),
        ]);
        const page = renderPage(<UnitTypesPage />, { path: "/admin/unit-types" });
        const names = () => screen.getAllByRole("link", { name: /^(Відділ|Кафедра)/ }).map((link) => link.textContent);

        await page.user.click(await screen.findByRole("button", { name: "Підрозділи" }));
        await waitFor(() => expect(names()).toEqual(["Відділ", "Кафедра"]));
        await page.user.click(screen.getByRole("button", { name: "Підрозділи" }));
        await waitFor(() => expect(names()).toEqual(["Кафедра", "Відділ"]));
    });

    it("shows the shared catalog read-only to an organization's administrator", async () => {
        mockApi("get", "/api/v1/unit-types", makeUnitTypes());
        renderPage(<UnitTypesPage />, { path: "/admin/unit-types", user: organizationAdmin });

        expect(await screen.findByRole("link", { name: /^Кафедра/ })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /^Заклад/ })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Новий тип" })).not.toBeInTheDocument();
        expect(screen.getByText(/Каталог типів спільний для всіх організацій кабінету/)).toBeInTheDocument();
    });

    it("shows the server's message when the catalog cannot be loaded", async () => {
        mockApi("get", "/api/v1/unit-types", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<UnitTypesPage />, { path: "/admin/unit-types" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });
});

describe("UnitTypeEditorPage", () => {
    /**
     * Renders the editor of an existing type.
     * @param type The type.
     * @param user The signed-in user.
     * @returns The rendered page.
     */
    function renderExisting(type = makeUnitType(), user = userWith(Permissions.administrationAll, Permissions.structureManage)) {
        mockApi("get", "/api/v1/unit-types/{id}", type);
        return renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/:id", url: `/admin/unit-types/${type.id}`, user });
    }

    it("creates a type with its code, icon, level and order", async () => {
        const created = mockApi("post", "/api/v1/unit-types", { id: "t-new" });
        const page = renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/new" });

        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), "Цех");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "WORKSHOP");
        await page.user.click(screen.getByRole("radio", { name: "flask-conical" }));
        await page.user.click(screen.getByRole("checkbox", { name: /Це організація/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Тип підрозділу збережено");
        expect(await navigatedTo()).toBe("/admin/unit-types");
        expect(created[0]?.body).toEqual({
            name: "Цех",
            code: "WORKSHOP",
            description: null,
            icon: "flask-conical",
            isOrganization: true,
            sortOrder: 100,
        });
    });

    it("checks the name and the code", async () => {
        const created = mockApi("post", "/api/v1/unit-types", { id: "never" });
        const page = renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/new" });

        await page.user.type(await screen.findByRole("textbox", { name: /Код/ }), "цех №1");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть назву.")).toBeInTheDocument();
        expect(screen.getByText("Лише латинські літери, цифри, «-» та «_».")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("edits a type and keeps its values", async () => {
        const updated = mockApi("put", "/api/v1/unit-types/{id}");
        const page = renderExisting();

        const name = await screen.findByRole("textbox", { name: /Назва/ });
        expect(screen.getByRole("radio", { name: "graduation-cap" })).toBeChecked();
        await page.user.clear(name);
        await page.user.type(name, "Кафедра (навчальна)");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await navigatedTo()).toBe("/admin/unit-types");
        expect(updated[0]?.body).toEqual({
            name: "Кафедра (навчальна)",
            code: "DEPARTMENT",
            description: "Навчальний підрозділ",
            icon: "graduation-cap",
            isOrganization: false,
            sortOrder: 20,
            revision: "1",
        });
    });

    it("asks before unsaved changes are lost, a chosen icon too", async () => {
        const page = renderExisting();

        await page.user.click(await screen.findByRole("radio", { name: "flask-conical" }));
        leaveFor(page.router, "/admin/unit-types");
        expect(await answerConfirm(page.user, "Вийти без збереження")).toBe("Вийти без збереження?");

        expect(await navigatedTo()).toBe("/admin/unit-types");
    });

    it("cannot delete a type that units use", async () => {
        renderExisting(makeUnitType({ unitCount: 4 }));

        expect(await screen.findByRole("button", { name: "Видалити тип" })).toBeDisabled();
        expect(screen.getByText("Тип можна видалити, коли жоден підрозділ його не має.")).toBeInTheDocument();
    });

    it("deletes an unused type after confirmation", async () => {
        const deleted = mockApi("delete", "/api/v1/unit-types/{id}");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Видалити тип" }));
        expect(await answerConfirm(page.user, "Видалити")).toBe("Видалити тип підрозділу?");

        await findToast("Тип підрозділу видалено");
        expect(await navigatedTo()).toBe("/admin/unit-types");
        expect(deleted).toHaveLength(1);
    });

    it("shows the type read-only to an organization's administrator", async () => {
        renderExisting(makeUnitType(), organizationAdmin);

        expect(await screen.findByRole("textbox", { name: /Назва/ })).toBeDisabled();
        expect(screen.getByRole("textbox", { name: /Код/ })).toBeDisabled();
    });

    it("reports a refused save", async () => {
        mockApi("put", "/api/v1/unit-types/{id}", () => problem(409, "conflict", "Тип із таким кодом уже існує."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зберегти" }));

        await findToast("Тип із таким кодом уже існує.");
    });
});

describe("UnitTypeEditorPage — edge cases", () => {
    /**
     * Renders the editor of an existing type.
     * @param type The type.
     * @param user The signed-in user.
     * @returns The rendered page.
     */
    function renderType(type = makeUnitType(), user = userWith(Permissions.administrationAll, Permissions.structureManage)) {
        mockApi("get", "/api/v1/unit-types/{id}", type);
        return renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/:id", url: `/admin/unit-types/${type.id}`, user });
    }

    it("starts a new type with the default icon and order, and sends the description trimmed", async () => {
        const created = mockApi("post", "/api/v1/unit-types", { id: "t-new" });
        const page = renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/new" });

        expect(await screen.findByRole("radio", { name: "folder-tree" })).toBeChecked();
        expect(screen.getByRole("spinbutton", { name: /Порядок у списках/ })).toHaveValue(100);
        await page.user.type(screen.getByRole("textbox", { name: /Назва/ }), "Відділення");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "WARD");
        await page.user.type(screen.getByRole("textbox", { name: "Опис" }), "  Лікувальний підрозділ ");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Тип підрозділу збережено");
        expect(created[0]?.body).toMatchObject({ description: "Лікувальний підрозділ", icon: "folder-tree", isOrganization: false });
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("asks for a number as the order", async () => {
        const created = mockApi("post", "/api/v1/unit-types", { id: "never" });
        const page = renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/new" });

        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), "Цех");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "SHOP");
        await page.user.clear(screen.getByRole("spinbutton", { name: /Порядок у списках/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть число.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("shows the code and the number of units of the type in the header", async () => {
        renderType(makeUnitType({ unitCount: 4 }));

        expect(await screen.findByText("DEPARTMENT")).toBeInTheDocument();
        expect(screen.getByText("Підрозділів: 4")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Типи підрозділів" })).toHaveAttribute("href", "/admin/unit-types");
    });

    it("says in general words when the save fails without a message", async () => {
        mockApi("post", "/api/v1/unit-types", () => problem(500, "error", ""));
        const page = renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/new" });

        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), "Цех");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "SHOP");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await toastTone("Не вдалося зберегти тип підрозділу. Спробуйте ще раз.")).toBe("error");
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeEnabled();
    });

    it("does not delete a type when the confirmation is cancelled", async () => {
        const deleted = mockApi("delete", "/api/v1/unit-types/{id}");
        const page = renderType();

        await page.user.click(await screen.findByRole("button", { name: "Видалити тип" }));
        await answerConfirm(page.user, "Скасувати");

        expect(deleted).toHaveLength(0);
        expect(screen.getByRole("button", { name: "Видалити тип" })).toBeEnabled();
    });

    it("reports a refused deletion with the server's message and with a general one", async () => {
        mockApi("delete", "/api/v1/unit-types/{id}", () => problem(409, "in_use", "Тип використовується."));
        const page = renderType();

        await page.user.click(await screen.findByRole("button", { name: "Видалити тип" }));
        await answerConfirm(page.user, "Видалити");
        expect(await toastTone("Тип використовується.")).toBe("error");

        mockApi("delete", "/api/v1/unit-types/{id}", () => problem(500, "error", ""));
        await page.user.click(screen.getByRole("button", { name: "Видалити тип" }));
        await answerConfirm(page.user, "Видалити");
        expect(await toastTone("Не вдалося виконати дію. Спробуйте ще раз.")).toBe("error");
    });

    it("says that a type that does not exist is not found", async () => {
        mockApi("get", "/api/v1/unit-types/{id}", () => problem(404, "not_found", "Тип не знайдено."));
        renderPage(<UnitTypeEditorPage />, { path: "/admin/unit-types/:id", url: "/admin/unit-types/missing" });

        expect(await screen.findByText("Тип підрозділу не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До типів підрозділів" })).toHaveAttribute("href", "/admin/unit-types");
        expect(screen.getByRole("heading", { level: 1, name: "Тип підрозділу" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Типи підрозділів" })).toHaveAttribute("href", "/admin/unit-types");
        expect(screen.queryByRole("button", { name: "Зберегти" })).not.toBeInTheDocument();
    });

    it("explains to an organization's administrator why the catalog is read-only and offers no buttons", async () => {
        renderType(makeUnitType(), organizationAdmin);

        expect(await screen.findByText(/Каталог типів спільний для всіх організацій кабінету/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зберегти" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Видалити тип" })).not.toBeInTheDocument();
        expect(screen.getByRole("spinbutton", { name: /Порядок у списках/ })).toBeDisabled();
    });
});
