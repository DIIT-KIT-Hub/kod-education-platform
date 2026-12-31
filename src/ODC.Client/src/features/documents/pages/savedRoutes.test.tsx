import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { inTurn, makeRoute, makeRouteMember } from "@/features/documents/testing/helpers";
import { makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { SavedRouteEditorPage } from "./SavedRouteEditorPage";
import { SavedRoutesPage } from "./SavedRoutesPage";

/** The person's own route. */
const own = makeRoute({ id: "r-1", name: "Накази" });

/** A route of the organization the person may only use. */
const shared = makeRoute({
    id: "r-2",
    name: "Комісія",
    isShared: true,
    canEdit: false,
    stages: [
        {
            participants: [makeRouteMember("u-4", "Мельник Анна", true, "Approve"), makeRouteMember("u-5", "Савченко Іван", false)],
            daysLimit: null,
            conditions: [],
        },
    ],
});

/** An author who does not keep the base routes of the organization. */
const author = makeUser({ permissions: ["documents.view", "documents.create"] });

/**
 * Renders the list.
 * @param routes The saved routes.
 * @param user Who opened it (everything allowed by default).
 * @returns The page.
 */
function renderList(routes: Schemas["SavedRouteDto"][], user = makeUser()) {
    mockApi("get", "/api/v1/saved-routes", routes);
    return renderPage(<SavedRoutesPage />, { path: "/documents/routes", url: "/documents/routes", user });
}

/**
 * Renders the editor.
 * @param url The address: a new route, a copy or a change.
 * @param user Who opened it (everything allowed by default).
 * @returns The page.
 */
function renderEditor(url: string, user = makeUser()) {
    mockApi("get", "/api/v1/saved-routes", [own, shared]);
    mockApi("get", "/api/v1/document-types", []);
    mockApi("get", "/api/v1/documents/author-units", []);
    return renderPage(<SavedRouteEditorPage />, {
        path: url.endsWith("/edit") ? "/documents/routes/:id/edit" : "/documents/routes/new",
        url,
        user,
    });
}

/**
 * The row of a route.
 * @param name Its name.
 * @returns The row.
 */
async function rowOf(name: string): Promise<HTMLElement> {
    return (await screen.findByText(name)).closest("tr") as HTMLElement;
}

describe("SavedRoutesPage", () => {
    it("draws every route with its people and offers what the person may do", async () => {
        const page = renderList([own, shared]);
        await page.user.click(await screen.findByRole("link", { name: "Мої (1)" }));
        const mine = await rowOf("Накази");
        // Two participants, then two stages.
        expect(within(mine).getAllByRole("cell", { name: "2" })).toHaveLength(2);
        expect(within(mine).getByText("Коваль Ірина Петрівна (підписує) → Шевчук Петро (підписує)")).toBeInTheDocument();
        expect(within(mine).getByRole("link", { name: "Накази" })).toHaveAttribute("href", "/documents/routes/r-1/edit");
        // The row is the way to the editor: no second link to it stands among the buttons.
        expect(within(mine).queryByRole("link", { name: "Редагувати" })).not.toBeInTheDocument();
        expect(within(mine).getByRole("link", { name: "Створити документ" })).toHaveAttribute("href", "/documents/new");

        await page.user.click(screen.getByRole("link", { name: "Базові (1)" }));
        const theirs = await rowOf("Комісія");
        expect(within(theirs).getByRole("cell", { name: "2" })).toBeInTheDocument();
        expect(within(theirs).getByRole("cell", { name: "1" })).toBeInTheDocument();
        // One stage: they act in any order, so no arrow stands between them.
        expect(within(theirs).getByText("Мельник Анна (погоджує), Савченко Іван (підписує, не може взяти участь)")).toBeInTheDocument();
        expect(screen.queryByText("Накази")).not.toBeInTheDocument();
        // Nothing of theirs opens: the person may not change it.
        expect(within(theirs).queryByRole("link", { name: "Комісія" })).not.toBeInTheDocument();
        expect(within(theirs).queryByRole("link", { name: "Редагувати" })).not.toBeInTheDocument();
        expect(within(theirs).queryByRole("button", { name: "Видалити" })).not.toBeInTheDocument();
        expect(within(theirs).getByRole("link", { name: "Створити копію" })).toBeInTheDocument();
    });

    it("shows ten routes a page and sorts them by the number of their people", async () => {
        mockApi(
            "get",
            "/api/v1/saved-routes",
            Array.from({ length: 12 }, (_, index) =>
                makeRoute({
                    id: `r-${index}`,
                    name: `Маршрут ${index}`,
                    stages: inTurn(
                        ...Array.from({ length: index + 1 }, (_person, place) => makeRouteMember(`u-${place}`, `Коваль ${place}`)),
                    ),
                }),
            ),
        );
        const { user } = renderPage(<SavedRoutesPage />, { path: "/documents/routes", user: author });

        const table = await screen.findByRole("table");
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(3));

        await user.click(screen.getByRole("button", { name: "Учасників" }));
        await user.click(screen.getByRole("button", { name: "Учасників" }));
        expect(screen.getByRole("columnheader", { name: /^Учасників/ })).toHaveAttribute("aria-sort", "descending");
        const rows = within(screen.getByRole("table")).getAllByRole("row");
        expect(rows).toHaveLength(11);
        expect(rows[1]).toHaveTextContent("Маршрут 11");
    });

    it("searches both tabs by a person and offers to clear a search that found nothing", async () => {
        const page = renderList([own, shared]);
        await page.user.type(await screen.findByRole("searchbox"), "Коваль");
        expect(await screen.findByRole("link", { name: "Базові (0)" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Мої (1)" })).toBeInTheDocument();
        expect(screen.getByText("Змініть пошук або перегляньте іншу вкладку: там є збіги.")).toBeInTheDocument();
        await page.user.click(screen.getByRole("link", { name: "Мої (1)" }));
        expect(await screen.findByText("Накази")).toBeInTheDocument();

        await page.user.type(screen.getByRole("searchbox"), "ЯЯ");
        expect(await screen.findByText("Маршрутів не знайдено")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скинути фільтри" }));
        expect(await screen.findByText("Накази")).toBeInTheDocument();
    });

    it("offers a base route only to those who keep them", async () => {
        const page = renderList([own]);
        expect(await screen.findByText("Базових маршрутів ще немає")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Новий базовий маршрут" })).toHaveLength(1);
        await page.user.click(screen.getByRole("link", { name: "Мої (1)" }));
        expect(await screen.findByRole("link", { name: "Новий маршрут" })).toBeInTheDocument();
        page.unmount();

        renderList([own, shared], author);
        expect(await screen.findByText(/Ці маршрути пропонує організація/)).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Новий базовий маршрут" })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Новий маршрут" })).toBeInTheDocument();
    });

    it("shows an author without base routes only their own, without tabs", async () => {
        renderList([own], author);
        await rowOf("Накази");
        expect(screen.queryByRole("navigation", { name: "Чиї маршрути" })).not.toBeInTheDocument();
    });

    it("opens a route by a press anywhere in its row, but not by its buttons", async () => {
        const { user } = renderList([own], author);
        const row = await rowOf("Накази");
        await user.click(within(row).getByRole("button", { name: "Видалити" }));
        const question = (await screen.findByRole("heading", { name: "Видалити маршрут?" })).closest("dialog") as HTMLElement;
        await user.click(within(question).getByRole("button", { name: "Скасувати" }));
        // Still here.
        await user.click(within(await rowOf("Накази")).getByText(/^Коваль Ірина Петрівна/));
        expect(await navigatedTo()).toBe("/documents/routes/r-1/edit");
    });

    it("deletes a route after a question", async () => {
        const deleted = mockApi("delete", "/api/v1/saved-routes/{id}", 204);
        const page = renderList([own], author);
        await page.user.click(within(await rowOf("Накази")).getByRole("button", { name: "Видалити" }));
        const question = (await screen.findByRole("heading", { name: "Видалити маршрут?" })).closest("dialog") as HTMLElement;
        expect(question).toHaveTextContent("Уже створені документи не зміняться.");
        mockApi("get", "/api/v1/saved-routes", []);
        await page.user.click(within(question).getByRole("button", { name: "Видалити маршрут" }));

        expect(await screen.findByText("Маршрут видалено")).toBeInTheDocument();
        expect(deleted[0]?.path).toBe("/api/v1/saved-routes/r-1");
        expect(await screen.findByText("Збережених маршрутів ще немає")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Новий маршрут" })).toHaveLength(1);
    });
});

describe("SavedRouteEditorPage", () => {
    it("creates a route after its name and people are given", async () => {
        const created = mockApi("post", "/api/v1/saved-routes", { id: "r-9" });
        mockApi("get", "/api/v1/documents/signers", [
            { id: "u-7", fullName: "Бондар Олег", email: "u-7@example.com", position: null, photoId: null },
        ]);
        const page = renderEditor("/documents/routes/new", author);
        expect(await screen.findByRole("button", { name: "Зберегти маршрут" })).toBeDisabled();
        // Base routes are for those who have the permission.
        expect(screen.queryByRole("radiogroup", { name: "Для кого маршрут" })).not.toBeInTheDocument();
        await page.user.type(screen.getByRole("searchbox"), "Бо");
        await page.user.click(await screen.findByRole("button", { name: /Бондар Олег/ }));

        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));
        expect(screen.getByRole("alert")).toHaveTextContent("Вкажіть назву маршруту.");
        const name = screen.getByRole("textbox", { name: /Назва маршруту/ });
        expect(name).toHaveFocus();
        await page.user.type(name, "накази");
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));
        expect(screen.getByRole("alert")).toHaveTextContent("Маршрут із такою назвою вже є. Вкажіть іншу назву.");
        await page.user.type(name, " 2");
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/routes");
        expect(created[0]?.body).toMatchObject({
            name: "накази 2",
            isShared: false,
            signatureFormat: null,
            stages: [{ participants: [{ userId: "u-7", role: "Sign" }] }],
        });
    });

    it("changes a route, its scope and its format", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const page = renderEditor("/documents/routes/r-1/edit");
        expect(await screen.findByRole("textbox", { name: /Назва маршруту/ })).toHaveValue("Накази");
        await page.user.click(screen.getByText("Базовий"));
        await page.user.click(screen.getByText("Формат підпису для всіх підписантів"));
        await page.user.click(screen.getByText("Обрати формат"));
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({
            isShared: true,
            signatureFormat: "AsicE",
            signaturePackaging: "Enveloped",
            signatureLevel: "B-LT",
            revision: "1",
        });
    });

    it("keeps the choice for recipients in the EU with a format they can read", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const page = renderEditor("/documents/routes/r-1/edit");
        await page.user.click(await screen.findByText("Формат підпису для всіх підписантів"));
        await page.user.click(screen.getByRole("checkbox", { name: /^Для отримувачів у ЄС/ }));
        // «За типом файлу» would sign other files as CAdES.
        expect(screen.queryByText("За типом файлу")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({ signatureFormat: "PAdES", signatureLevel: "B-LT", signatureInternational: true });
    });

    it("starts a base route from its section, but only for those who keep them", async () => {
        const page = renderEditor("/documents/routes/new?scope=base");
        expect(await screen.findByRole("heading", { name: "Новий базовий маршрут" })).toBeInTheDocument();
        expect(screen.getByRole("radio", { name: /Базовий/ })).toBeChecked();
        page.unmount();

        renderEditor("/documents/routes/new?scope=base", author);
        expect(await screen.findByRole("heading", { name: "Новий маршрут" })).toBeInTheDocument();
    });

    it("starts a copy with a free name and without those who may not take part", async () => {
        renderEditor("/documents/routes/new?copy=r-2");

        expect(await screen.findByRole("textbox", { name: /Назва маршруту/ })).toHaveValue("Комісія (копія)");
        expect(screen.getByText(/Зараз не можуть взяти участь у маршруті: Савченко Іван/)).toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: "Прибрати" })).toHaveLength(1);
    });

    it("keeps no format of the signature with a route nobody signs", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const page = renderEditor("/documents/routes/r-1/edit");
        expect(await screen.findByRole("textbox", { name: /Назва маршруту/ })).toHaveValue("Накази");
        await chooseOption(page.user, "Що має зробити Коваль Ірина Петрівна", "Погоджує");
        expect(screen.getByText("Формат підпису для всіх підписантів")).toBeInTheDocument();
        await chooseOption(page.user, "Що має зробити Шевчук Петро", "Отримує копію");
        expect(screen.queryByText("Формат підпису для всіх підписантів")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({
            signatureFormat: null,
            stages: [{ participants: [{ userId: "u-1", role: "Approve" }] }, { participants: [{ userId: "u-2", role: "Inform" }] }],
        });
    });

    it("shows the server's refusal of a name under the field", async () => {
        mockApi("put", "/api/v1/saved-routes/{id}", problem(409, "saved_route_name_taken", "Маршрут із такою назвою вже є."));
        const page = renderEditor("/documents/routes/r-1/edit");
        await page.user.type(await screen.findByRole("textbox", { name: /Назва маршруту/ }), " відділу");
        await page.user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByRole("alert")).toHaveTextContent("Маршрут із такою назвою вже є.");
    });

    it("says when a route cannot be changed", async () => {
        renderEditor("/documents/routes/r-2/edit", author);

        expect(await screen.findByText("Маршрут не можна змінити")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До маршрутів" })).toHaveAttribute("href", "/documents/routes");
    });
});
