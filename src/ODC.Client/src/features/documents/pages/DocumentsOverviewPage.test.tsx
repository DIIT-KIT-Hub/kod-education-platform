import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { DocumentsOverviewPage } from "./DocumentsOverviewPage";

/** Two days in seconds. */
const twoDays = 172_800;

/**
 * The overview as the server returns it.
 * @param overrides Changed fields.
 * @returns The overview.
 */
function makeOverview(overrides: Partial<Schemas["DocumentsOverviewDto"]> = {}): Schemas["DocumentsOverviewDto"] {
    return {
        days: 30,
        inWork: 12,
        overdue: 3,
        finished: 40,
        averageSeconds: twoDays,
        medianSeconds: 7200,
        longestWaiting: [
            {
                id: "doc-1",
                registrationNumber: "2027/0001",
                title: "Наказ про відпустки",
                waitingSince: "2027-01-08T09:00:00Z",
                dueAt: "2020-01-12T21:59:59Z",
                waitingFor: [makeUserRef({ id: "u-2", fullName: "Бондар Олег" }), makeUserRef({ id: "u-3", fullName: "Шевчук Петро" })],
            },
        ],
        mostOverdue: [
            {
                person: makeUserRef({ id: "u-2", fullName: "Бондар Олег" }),
                position: "Інженер · Відділ розробки",
                count: 3,
                earliestDueAt: "2027-01-02T21:59:59Z",
            },
        ],
        ...overrides,
    };
}

/**
 * Renders the page.
 * @param url The address.
 * @returns The rendered page.
 */
function renderOverview(url = "/documents/overview") {
    return renderPage(<DocumentsOverviewPage />, { path: "/documents/overview", url });
}

beforeEach(() => {
    mockApi("get", "/api/v1/documents/search-index", { indexed: 25, pending: 0, noText: 4, unsupported: 2, failed: 1 });
});

describe("DocumentsOverviewPage", () => {
    it("shows what can be searched and has the texts read anew after a question", async () => {
        mockApi("get", "/api/v1/documents/overview", makeOverview());
        const rebuilds = mockApi("post", "/api/v1/documents/search-index/rebuild");
        const { user } = renderOverview();

        expect(await screen.findByText("Без текстового шару")).toBeInTheDocument();
        expect(screen.getByText("25")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Переіндексувати" }));
        const question = within(await screen.findByRole("dialog"));
        expect(rebuilds).toHaveLength(0);
        await user.click(question.getByRole("button", { name: "Переіндексувати" }));

        expect(await screen.findByText("Переіндексацію розпочато")).toBeInTheDocument();
        expect(rebuilds).toHaveLength(1);
    });

    it("shows the figures, the times and both lists", async () => {
        const calls = mockApi("get", "/api/v1/documents/overview", makeOverview());
        renderOverview();

        const figures = within(await screen.findByRole("region", { name: "Показники" }));
        expect(figures.getByText("12")).toBeInTheDocument();
        expect(figures.getByText("Завершено за 30 днів")).toBeInTheDocument();
        expect(calls[0]?.query.get("days")).toBe("30");
        expect(screen.getByText("2 дні")).toBeInTheDocument();
        expect(screen.getByText("2 години")).toBeInTheDocument();

        const waiting = within(screen.getByRole("table", { name: "Чекають найдовше" }));
        expect(waiting.getByRole("link", { name: "Наказ про відпустки" })).toHaveAttribute("href", "/documents/doc-1");
        expect(waiting.getByText("Бондар Олег, Шевчук Петро")).toBeInTheDocument();
        expect(waiting.getByText(/^Прострочено на/)).toBeInTheDocument();

        const people = within(screen.getByRole("table", { name: "Прострочені документи за людьми" }));
        expect(people.getByText("Інженер · Відділ розробки")).toBeInTheDocument();
        expect(people.getByText("02.01.2027")).toBeInTheDocument();
    });

    it("opens a document that waits by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/documents/overview", makeOverview());
        const { user } = renderOverview();

        await user.click(await screen.findByText("Бондар Олег, Шевчук Петро"));

        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("pages each list by ten and sorts one without touching the other", async () => {
        const letters = "АБВГДЕЖЗІКЛМ";
        mockApi(
            "get",
            "/api/v1/documents/overview",
            makeOverview({
                longestWaiting: Array.from({ length: 12 }, (_, index) => ({
                    id: `doc-${index + 1}`,
                    registrationNumber: `2027/${index + 1}`,
                    title: `Наказ ${letters[index] ?? ""}`,
                    waitingSince: "2027-01-08T09:00:00Z",
                    dueAt: null,
                    waitingFor: [],
                })),
                mostOverdue: Array.from({ length: 11 }, (_, index) => ({
                    person: makeUserRef({ id: `u-${index + 1}`, fullName: `Працівник ${letters[index] ?? ""}` }),
                    position: null,
                    count: 11 - index,
                    earliestDueAt: "2027-01-02T21:59:59Z",
                })),
            }),
        );
        const { user } = renderOverview();

        const waiting = within(await screen.findByRole("table", { name: "Чекають найдовше" }));
        const people = within(screen.getByRole("table", { name: "Прострочені документи за людьми" }));
        expect(waiting.getAllByRole("link")).toHaveLength(10);
        expect(people.getAllByRole("row")).toHaveLength(11);

        await user.click(waiting.getByRole("button", { name: "Документ" }));
        await user.click(waiting.getByRole("button", { name: "Документ" }));
        await waitFor(() => expect(waiting.getAllByRole("link")[0]).toHaveTextContent("Наказ М"));
        expect(people.getAllByRole("row")[1]).toHaveTextContent("Працівник А");

        await user.click(people.getByRole("button", { name: "Прострочено документів" }));
        await waitFor(() => expect(people.getAllByRole("row")[1]).toHaveTextContent("Працівник Л"));
        expect(waiting.getAllByRole("link")[0]).toHaveTextContent("Наказ М");
    });

    it("asks for another period", async () => {
        const calls = mockApi("get", "/api/v1/documents/overview", makeOverview());
        const { user } = renderOverview();

        await user.click(await screen.findByRole("radio", { name: "90 днів" }));

        await waitFor(() => expect(calls.at(-1)?.query.get("days")).toBe("90"));
        expect(screen.getByRole("radio", { name: "90 днів" })).toBeChecked();
    });

    it("says so when nothing waits and nothing was finished", async () => {
        mockApi(
            "get",
            "/api/v1/documents/overview",
            makeOverview({
                inWork: 0,
                overdue: 0,
                finished: 0,
                averageSeconds: null,
                medianSeconds: null,
                longestWaiting: [],
                mostOverdue: [],
            }),
        );
        renderOverview();

        expect(await screen.findByText("За цей період документів не завершено")).toBeInTheDocument();
        expect(screen.getByText("Жоден документ не чекає")).toBeInTheDocument();
        expect(screen.getByText("Прострочених документів немає")).toBeInTheDocument();
    });

    it("shows a skeleton while it loads", async () => {
        mockApi("get", "/api/v1/documents/overview", () => new Promise(() => undefined));
        renderOverview();

        expect((await screen.findAllByRole("status", { name: "Завантаження" })).length).toBeGreaterThan(0);
    });
});
