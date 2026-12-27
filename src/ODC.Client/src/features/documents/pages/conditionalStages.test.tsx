import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import {
    answerQuestion,
    makeCapture,
    makeCondition,
    makeField,
    makeRoute,
    makeRouteMember,
    makeTypeOption,
    typeIds,
} from "@/features/documents/testing/helpers";
import { makeProfile, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption, optionsOf } from "@/test/signing";
import { DocumentEditorPage } from "./DocumentEditorPage";
import { SavedRouteEditorPage } from "./SavedRouteEditorPage";

/** The type the route is written for. */
const invoice = makeTypeOption("type-1", "Рахунок", { fields: [makeField({ key: "sum", label: "Сума", kind: "Number" }), makeField()] });

/** The units of the author. */
const units: Schemas["UnitOptionDto"][] = [
    { id: "unit-0", name: "Організація", code: "ORG", isOrganization: true, depth: 0 },
    { id: "unit-1", name: "Бухгалтерія", code: "ACC", isOrganization: false, depth: 1 },
];

/** A base route: the head signs, and the financial director approves invoices above 100 000. */
const base = makeRoute({
    id: "r-1",
    name: "Рахунки",
    isShared: true,
    forTypeId: "type-1",
    stages: [
        {
            participants: [makeRouteMember("u-2", "Шевчук Петро", true, "Approve")],
            daysLimit: null,
            conditions: [makeCondition()],
        },
        { participants: [makeRouteMember("u-1", "Коваль Ірина")], daysLimit: null, conditions: [] },
    ],
});

beforeEach(() => {
    mockApi("post", "/api/v1/documents/readings", makeCapture());
    mockApi("get", "/api/v1/saved-routes", [base]);
    mockApi("get", "/api/v1/documents/author-units", units);
    mockApi("get", "/api/v1/profile", makeProfile());
    mockApi("get", "/api/v1/document-types", [makeTypeOption(typeIds.memo, "Службова записка"), invoice]);
    mockApi("get", "/api/v1/document-templates", []);
});

describe("the conditions in a base route", () => {
    /**
     * Opens the editor of the base route.
     * @returns The page.
     */
    function renderRoute() {
        return renderPage(<SavedRouteEditorPage />, { path: "/documents/routes/:id/edit", url: "/documents/routes/r-1/edit" });
    }

    it("are changed by what the type of the route has and sent with it", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const { user } = renderRoute();
        const first = await screen.findByRole("group", { name: "Умови етапу 1" });
        const number = await within(first).findByRole("textbox", { name: "Число" });
        expect(number).toHaveValue("100000");
        expect(await optionsOf(user, "Від чого залежить етап")).toEqual(["Підрозділ", "Вид документа", "Сума"]);

        await user.clear(number);
        await user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));
        expect(await within(first).findByText("Вкажіть число, наприклад 1250,50.")).toBeInTheDocument();
        await waitFor(() => expect(number).toHaveFocus());
        expect(updated).toHaveLength(0);

        await user.type(number, "250000,5");
        await chooseOption(user, "Порівняння", "не менше ніж");
        await user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({
            isShared: true,
            forTypeId: "type-1",
            stages: [
                { conditions: [{ field: "sum", operator: "GreaterOrEqual", values: ["250000,5"] }] },
                { participants: [{ userId: "u-1", role: "Sign" }] },
            ],
        });
    });

    it("list several units and are taken away", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const { user } = renderRoute();
        await screen.findByRole("textbox", { name: "Число" });
        await chooseOption(user, "Від чого залежить етап", "Підрозділ");
        await chooseOption(user, "Порівняння", "одне з");
        await chooseOption(user, "Додати значення", "Бухгалтерія");
        await chooseOption(user, "Додати значення", "Організація");
        await user.click(screen.getByRole("button", { name: "Прибрати значення «Організація»" }));
        await user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({ stages: [{ conditions: [{ field: "$unit", operator: "In", values: ["unit-1"] }] }, {}] });
    });

    it("stay only in a base route", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const { user } = renderRoute();
        await screen.findByRole("group", { name: "Умови етапу 1" });
        await user.click(screen.getByText("Для себе"));

        expect(screen.queryByRole("group", { name: "Умови етапу 1" })).not.toBeInTheDocument();
        expect(screen.getByText(/Умови етапів зберігає лише базовий маршрут/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        const body = updated[0]?.body as { readonly forTypeId?: string; readonly stages: { readonly conditions?: unknown }[] };
        expect(body.forTypeId).toBeUndefined();
        expect(body.stages.map((stage) => stage.conditions)).toEqual([undefined, undefined]);
    });
});

describe("the conditional stages of a document", () => {
    /**
     * Opens a new invoice with the base route and its file.
     * @returns The page.
     */
    async function renderInvoice() {
        const page = renderPage(<DocumentEditorPage />, { path: "/documents/new", url: "/documents/new?route=r-1" });
        await screen.findByRole("heading", { name: "Новий документ" });
        await chooseOption(page.user, "Вид документа", "Рахунок");
        await chooseOption(page.user, "Підрозділ", "Бухгалтерія");
        await page.user.upload(
            page.container.querySelector<HTMLInputElement>('input[type="file"]') as HTMLInputElement,
            new File(["%PDF"], "Rahunok.pdf", { type: "application/pdf" }),
        );
        return page;
    }

    it("follow what is typed, and the author sends without a skipped one only after a question", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const { user } = await renderInvoice();
        expect(screen.getByText("Лише якщо: Сума > 100 000")).toBeInTheDocument();
        expect(screen.getByText("Залежить від даних документа")).toBeInTheDocument();

        const sum = screen.getByRole("textbox", { name: "Сума" });
        await user.type(sum, "100000,5");
        expect(screen.getByText("Етап буде в маршруті")).toBeInTheDocument();
        await user.clear(sum);
        await user.type(sum, "80000");
        expect(screen.getByText("Етап буде пропущено")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));
        expect(await screen.findByRole("dialog")).toHaveTextContent(
            "За умовами маршруту буде пропущено: етап 1 (Шевчук Петро), бо він лише для документів, де Сума > 100 000.",
        );
        await answerQuestion(user, "Скасувати");
        expect(created).toHaveLength(0);

        await user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));
        await answerQuestion(user, "Надіслати");
        await waitFor(() => expect(created).toHaveLength(1));
        // The server decides: the whole route goes to it with the conditions.
        const form = created[0]?.body as FormData;
        expect(form.get("stages[0].conditions[0].field")).toBe("sum");
        expect(form.get("stages[0].conditions[0].operator")).toBe("GreaterThan");
        expect(form.getAll("stages[0].conditions[0].values")).toEqual(["100000"]);
        expect(form.has("stages[1].conditions[0].field")).toBe(false);
    });

    it("stay on the route once the author takes the condition away", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const { user } = await renderInvoice();
        await user.type(screen.getByRole("textbox", { name: "Сума" }), "80000");
        await user.click(screen.getByRole("button", { name: "Завжди включати" }));

        expect(screen.queryByText(/Лише якщо/)).not.toBeInTheDocument();
        expect(screen.getByRole("group", { name: "Обраний маршрут" })).toHaveTextContent("Змінено в цьому документі");
        await user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        await waitFor(() => expect(created).toHaveLength(1));
        expect((created[0]?.body as FormData).has("stages[0].conditions[0].field")).toBe(false);
    });
});
