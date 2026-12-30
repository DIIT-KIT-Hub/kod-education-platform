import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makePage } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem, type RecordedRequest } from "@/test/server";
import {
    answerConfirm,
    choose,
    clearToastsAfterEach,
    findToast,
    ids,
    leaveFor,
    makeUnitDetails,
    makeUnitListItem,
    makeUnitOptions,
    makeUnitTypes,
    optionsOf,
    toastTone,
    userWith,
} from "@/features/admin/testing/helpers";
import { UnitEditorPage } from "./UnitEditorPage";
import { UnitsPage } from "./UnitsPage";

clearToastsAfterEach();

/** An administrator of one organization (structure rights, no cabinet-wide rights). */
const organizationAdmin = userWith(Permissions.structureView, Permissions.structureManage);

/**
 * The query of the last list request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

/**
 * Mocks the choices of the unit pages (registered after `/organization-units/{id}`, so they win over it).
 */
function mockChoices() {
    mockApi("get", "/api/v1/unit-types", makeUnitTypes());
    mockApi("get", "/api/v1/organization-units/options", makeUnitOptions());
}

describe("UnitsPage", () => {
    it("lists the units with their parent, type, staff and state", async () => {
        mockApi(
            "get",
            "/api/v1/organization-units/list",
            makePage([
                makeUnitListItem(),
                makeUnitListItem({ id: "u-2", name: "Університет", code: "UNI", parentName: null, isActive: false }),
            ]),
        );
        mockChoices();
        renderPage(<UnitsPage />, { path: "/admin/units" });

        const law = (await screen.findByRole("link", { name: /^Кафедра права/ })).closest("tr") as HTMLElement;
        expect(within(law).getByText("Університет")).toBeInTheDocument();
        expect(within(law).getByText("7")).toBeInTheDocument();
        expect(within(law).getByText("Активний")).toBeInTheDocument();
        expect(within(law).getAllByRole("link")).toHaveLength(1);
        expect(within(law).getByRole("link")).toHaveAttribute("href", `/admin/units/${ids.department}`);
        const top = screen.getByRole("link", { name: /^Університет/ }).closest("tr") as HTMLElement;
        expect(within(top).getByText("Організація верхнього рівня")).toBeInTheDocument();
        expect(within(top).getByText("Неактивний")).toBeInTheDocument();
    });

    it("filters by organization, type and search", async () => {
        const calls = mockApi("get", "/api/v1/organization-units/list", makePage([makeUnitListItem()]));
        mockChoices();
        const page = renderPage(<UnitsPage />, { path: "/admin/units" });
        await screen.findByRole("link", { name: /^Кафедра права/ });

        await choose(page.user, screen.getByRole("combobox", { name: "Організація" }), "Ліцей");
        await waitFor(() => expect(lastQuery(calls).OrganizationId).toBe(ids.otherOrganization));
        await choose(page.user, screen.getByRole("combobox", { name: "Тип" }), "Кафедра");
        await waitFor(() => expect(lastQuery(calls).TypeId).toBe(ids.departmentType));
        await page.user.type(screen.getByRole("searchbox"), "LAW{Enter}");
        await waitFor(() =>
            expect(lastQuery(calls)).toMatchObject({ Search: "LAW", OrganizationId: ids.otherOrganization, TypeId: ids.departmentType }),
        );
    });

    it("offers one action, a new unit: the tree, the types and the organizations have places of their own", async () => {
        mockApi("get", "/api/v1/organization-units/list", makePage([makeUnitListItem()]));
        mockChoices();
        renderPage(<UnitsPage />, { path: "/admin/units" });

        expect(await screen.findByRole("link", { name: "Новий підрозділ" })).toHaveAttribute("href", "/admin/units/new");
        for (const name of ["Нова організація", "Дерево", "Типи підрозділів"]) {
            expect(screen.queryByRole("link", { name })).not.toBeInTheDocument();
        }
    });

    it("opens a unit by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/organization-units/list", makePage([makeUnitListItem()]));
        mockChoices();
        const page = renderPage(<UnitsPage />, { path: "/admin/units" });

        const law = (await screen.findByRole("link", { name: /^Кафедра права/ })).closest("tr") as HTMLElement;
        await page.user.click(within(law).getByText("Активний"));

        expect(await navigatedTo()).toBe(`/admin/units/${ids.department}`);
    });

    it("sorts by the staff and the status", async () => {
        const calls = mockApi("get", "/api/v1/organization-units/list", makePage([makeUnitListItem()]));
        mockChoices();
        const page = renderPage(<UnitsPage />, { path: "/admin/units" });

        await page.user.click(await screen.findByRole("button", { name: "Працівники" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "staff", Descending: "false" }));
        await page.user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "status", Descending: "false" }));
    });

    it("leads out of an empty list with every filter cleared", async () => {
        const calls = mockApi("get", "/api/v1/organization-units/list", ({ query }) =>
            json(makePage(query.get("TypeId") ? [] : [makeUnitListItem()])),
        );
        mockChoices();
        const page = renderPage(<UnitsPage />, {
            path: "/admin/units",
            state: { view: `search=LAW&type=${ids.departmentType}&organization=${ids.otherOrganization}` },
        });

        const empty = (await screen.findByText("Підрозділів не знайдено")).parentElement as HTMLElement;
        await page.user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByRole("link", { name: /^Кафедра права/ })).toBeInTheDocument();
        expect(lastQuery(calls)).toEqual({ Page: "1", PageSize: "10", Descending: "false" });
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });
});

describe("UnitEditorPage", () => {
    /**
     * Renders the editor of a new unit.
     * @param view The view of the address (`top=true`, `parent=…`).
     * @param user The signed-in user.
     * @returns The rendered page.
     */
    function renderNew(view = "", user = userWith(Permissions.administrationAll, Permissions.structureManage)) {
        mockChoices();
        return renderPage(<UnitEditorPage />, { path: "/admin/units/new", user, state: view ? { view } : undefined });
    }

    /**
     * Renders the editor of an existing unit.
     * @param unit The unit.
     * @returns The rendered page.
     */
    function renderExisting(unit = makeUnitDetails()) {
        mockApi("get", "/api/v1/organization-units/{id}", unit);
        mockChoices();
        return renderPage(<UnitEditorPage />, { path: "/admin/units/:id", url: `/admin/units/${unit.id}` });
    }

    it("creates a unit under the first organization with a department type by default", async () => {
        const created = mockApi("post", "/api/v1/organization-units", { id: "u-new" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Повна назва/ }), " Кафедра історії ");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "HIST");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Підрозділ збережено");
        expect(await navigatedTo()).toBe("/admin/units");
        expect(created[0]?.body).toEqual({
            code: "HIST",
            name: "Кафедра історії",
            shortName: null,
            typeId: ids.departmentType,
            parentId: ids.organization,
            sortOrder: 0,
            isActive: true,
            edrpou: null,
        });
        expect(screen.queryByRole("textbox", { name: /ЄДРПОУ/ })).not.toBeInTheDocument();
    });

    it("keeps the state register's code of an organization and refuses a mistyped one", async () => {
        const updated = mockApi("put", "/api/v1/organization-units/{id}");
        const page = renderExisting(
            makeUnitDetails({
                type: { id: ids.organizationType, name: "Заклад", icon: "landmark", isOrganization: true },
                parentId: null,
                edrpou: "00032112",
            }),
        );

        const code = await screen.findByRole("textbox", { name: /Код ЄДРПОУ/ });
        expect(code).toHaveValue("00032112");
        await page.user.clear(code);
        await page.user.type(code, "00032113");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));
        expect(await screen.findByText("Перевірте код: 8 цифр, остання — контрольна.")).toBeInTheDocument();
        expect(updated).toHaveLength(0);

        // An empty one takes the code off.
        await page.user.clear(code);
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));
        await waitFor(() => expect(updated).toHaveLength(1));
        expect(updated[0]?.body).toMatchObject({ edrpou: "" });
    });

    it("asks for no code of the state register while an organization of the top level is being created", async () => {
        renderNew("top=true");

        expect(await screen.findByRole("textbox", { name: /Повна назва/ })).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: /ЄДРПОУ/ })).not.toBeInTheDocument();
    });

    it("takes the parent from the address only when it is one of the user's units", async () => {
        const page = renderNew(`parent=${ids.otherOrganization}`);
        expect(await screen.findByRole("combobox", { name: /Батьківський підрозділ/ })).toHaveTextContent("Ліцей");
        page.unmount();

        renderNew("parent=00000000-0000-0000-0000-00000000dead");
        expect(await screen.findByRole("combobox", { name: /Батьківський підрозділ/ })).toHaveTextContent("Університет");
    });

    it("registers a top-level organization and follows its creation in the background on its page", async () => {
        const created = mockApi("post", "/api/v1/organization-units", json({ id: "u-new" }, 202));
        const page = renderNew("top=true");

        expect(await screen.findByRole("heading", { name: "Нова організація" })).toBeInTheDocument();
        const crumbs = within(screen.getByRole("link", { name: "Організації та підрозділи" }).closest("nav") as HTMLElement);
        expect(crumbs.getByText("Нова організація")).toBeInTheDocument();
        expect(crumbs.queryByText("Новий підрозділ")).not.toBeInTheDocument();
        await page.user.type(screen.getByRole("textbox", { name: /Повна назва/ }), "Коледж");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "col");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Організацію зареєстровано. Сервер створює її базу даних — це може тривати кілька хвилин.");
        expect(await navigatedTo()).toBe("/admin/organizations/COL");
        expect(created[0]?.body).toMatchObject({ code: "col", parentId: null, typeId: ids.organizationType });
    });

    it("does not let an organization's administrator create a top-level organization", async () => {
        renderNew("top=true", organizationAdmin);

        expect(await screen.findByText(/Організації верхнього рівня створює лише адміністратор усіх організацій/)).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Повна назва/ })).toBeDisabled();
    });

    it("checks the name and the code", async () => {
        const created = mockApi("post", "/api/v1/organization-units", { id: "never" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Код/ }), "Каф 1");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть назву.")).toBeInTheDocument();
        expect(screen.getByText("Лише латинські літери, цифри, «-» та «_».")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("edits a unit and can deactivate it", async () => {
        const updated = mockApi("put", "/api/v1/organization-units/{id}");
        const page = renderExisting();

        expect(await screen.findByRole("textbox", { name: /Повна назва/ })).toHaveValue("Кафедра права");
        await page.user.click(screen.getByRole("checkbox", { name: /Активний/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await navigatedTo()).toBe("/admin/units");
        expect(updated[0]?.body).toEqual({
            code: "LAW",
            name: "Кафедра права",
            shortName: "КП",
            typeId: ids.departmentType,
            parentId: ids.organization,
            sortOrder: 5,
            isActive: false,
            edrpou: null,
            revision: "1",
        });
    });

    it("asks before unsaved changes are lost", async () => {
        const page = renderExisting();

        await page.user.type(await screen.findByRole("textbox", { name: /Повна назва/ }), " і політології");
        leaveFor(page.router, "/admin/units");
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Вийти без збереження?");
        expect(screen.getByRole("textbox", { name: /Повна назва/ })).toHaveValue("Кафедра права і політології");

        leaveFor(page.router, "/admin/units");
        await answerConfirm(page.user, "Вийти без збереження");
        expect(await navigatedTo()).toBe("/admin/units");
    });

    it("shows a unit of an organization the user does not manage read-only", async () => {
        renderExisting(makeUnitDetails({ canManage: false }));

        expect(await screen.findByText(/структурою якої Ви не керуєте/)).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Повна назва/ })).toBeDisabled();
    });

    it("reports a refused save", async () => {
        mockApi("put", "/api/v1/organization-units/{id}", () => problem(409, "conflict", "Підрозділ із таким кодом уже існує."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зберегти" }));

        await findToast("Підрозділ із таким кодом уже існує.");
    });
});

describe("UnitEditorPage — choices and failures", () => {
    /**
     * Renders the editor of a new unit.
     * @param user The signed-in user.
     * @returns The rendered page.
     */
    function openNew(user = userWith(Permissions.administrationAll, Permissions.structureManage)) {
        mockChoices();
        return renderPage(<UnitEditorPage />, { path: "/admin/units/new", user });
    }

    /**
     * Renders the editor of an existing unit.
     * @param unit The unit.
     * @param user The signed-in user.
     * @returns The rendered page.
     */
    function openExisting(unit = makeUnitDetails(), user = userWith(Permissions.administrationAll, Permissions.structureManage)) {
        mockApi("get", "/api/v1/organization-units/{id}", unit);
        mockChoices();
        return renderPage(<UnitEditorPage />, { path: "/admin/units/:id", url: `/admin/units/${unit.id}`, user });
    }

    it("asks for a type when the catalog has none", async () => {
        const created = mockApi("post", "/api/v1/organization-units", { id: "never" });
        mockApi("get", "/api/v1/unit-types", []);
        mockApi("get", "/api/v1/organization-units/options", makeUnitOptions());
        const page = renderPage(<UnitEditorPage />, { path: "/admin/units/new" });

        await page.user.type(await screen.findByRole("textbox", { name: /Повна назва/ }), "Кафедра історії");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "HIST");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Оберіть тип.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("lists the organization types first and leads a cabinet-wide administrator to the types catalog", async () => {
        const rendered = openNew();

        const type = await screen.findByRole("combobox", { name: /^Тип/ });
        expect(await optionsOf(rendered.user, type)).toEqual(["Заклад · організація", "Кафедра"]);
        expect(screen.getByRole("link", { name: "Додайте його" })).toHaveAttribute("href", "/admin/unit-types/new");
        expect(screen.getByText("Без батьківського підрозділу — окрема організація верхнього рівня.")).toBeInTheDocument();
    });

    it("offers a cabinet-wide administrator to make a unit an organization of the top level", async () => {
        const rendered = openNew();

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(await optionsOf(rendered.user, parent)).toEqual([
            "— немає (організація верхнього рівня) —",
            "Університет",
            "Кафедра права",
            "Ліцей",
        ]);
    });

    it("offers an organization's administrator only the units of their organizations", async () => {
        const rendered = openNew(organizationAdmin);

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(await optionsOf(rendered.user, parent)).toEqual(["Університет", "Кафедра права", "Ліцей"]);
        expect(screen.getByText("Лише підрозділи організацій, структурою яких Ви керуєте.")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Додайте його" })).not.toBeInTheDocument();
    });

    it("offers no top level for a unit inside an organization, even to a cabinet-wide administrator", async () => {
        const rendered = openExisting();

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(await optionsOf(rendered.user, parent)).toEqual(["Університет", "Ліцей"]);
    });

    it("keeps an organization at the top level: nothing else is offered to a cabinet-wide administrator", async () => {
        const rendered = openExisting(makeUnitDetails({ parentId: null, name: "Університет" }));

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(await optionsOf(rendered.user, parent)).toEqual(["— немає (організація верхнього рівня) —"]);
    });

    it("lets an organization's administrator keep the top level of an organization they manage", async () => {
        const rendered = openExisting(makeUnitDetails({ parentId: null, name: "Університет" }), organizationAdmin);

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(parent).toHaveTextContent("— немає (організація верхнього рівня) —");
        expect((await optionsOf(rendered.user, parent))[0]).toBe("— немає (організація верхнього рівня) —");
    });

    it("does not offer a unit as its own parent and leads to the unit's page", async () => {
        const rendered = openExisting();

        const parent = await screen.findByRole("combobox", { name: /Батьківський підрозділ/ });
        expect(await optionsOf(rendered.user, parent)).not.toContain("Кафедра права");
        expect(screen.getByRole("link", { name: "Переглянути" })).toHaveAttribute("href", `/structure/${ids.department}`);
    });

    it("sends the short name and the order of a new unit", async () => {
        const created = mockApi("post", "/api/v1/organization-units", { id: "u-new" });
        const page = openNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Повна назва/ }), "Кафедра історії");
        await page.user.type(screen.getByRole("textbox", { name: "Скорочена назва" }), "КІ");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "HIST");
        const order = screen.getByRole("spinbutton", { name: "Порядок відображення" });
        await page.user.clear(order);
        await page.user.type(order, "7");
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await findToast("Підрозділ збережено");
        expect(created[0]?.body).toMatchObject({ shortName: "КІ", sortOrder: 7, name: "Кафедра історії" });
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("asks for a number as the order", async () => {
        const created = mockApi("post", "/api/v1/organization-units", { id: "never" });
        const page = openNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Повна назва/ }), "Кафедра історії");
        await page.user.type(screen.getByRole("textbox", { name: /Код/ }), "HIST");
        await page.user.clear(screen.getByRole("spinbutton", { name: "Порядок відображення" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть число.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("says in general words when the save fails without a message", async () => {
        mockApi("put", "/api/v1/organization-units/{id}", () => problem(500, "error", ""));
        const page = openExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зберегти" }));

        expect(await toastTone("Не вдалося зберегти підрозділ. Спробуйте ще раз.")).toBe("error");
    });

    it("keeps the frame of the page when a choice cannot be loaded", async () => {
        mockChoices();
        mockApi("get", "/api/v1/unit-types", () => problem(500, "error", "Каталог недоступний."));
        renderPage(<UnitEditorPage />, { path: "/admin/units/new" });

        await findToast("Каталог недоступний.");
        expect(screen.getByRole("heading", { level: 1, name: "Підрозділ" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зберегти" })).not.toBeInTheDocument();
    });
});
