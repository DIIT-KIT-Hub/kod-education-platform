import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeAuthContext } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { AppealTopicsPage } from "./AppealTopicsPage";
import { NonWorkingDaysPage } from "./NonWorkingDaysPage";

/**
 * The texts of the first cells of a table, row by row.
 * @param name The name of the table.
 * @returns The texts.
 */
function firstCells(name: string): (string | null)[] {
    const [, ...rows] = within(screen.getByRole("table", { name })).getAllByRole("row");
    return rows.map((row) => within(row).getAllByRole("cell")[0]?.textContent ?? null);
}

/** Twelve topics: their order goes against their names, and only the fifth is inactive. */
const manyTopics = Array.from({ length: 12 }, (_, index) => ({
    id: `topic-${index + 1}`,
    name: `Тема ${index + 1}`,
    sortOrder: 120 - index,
    isActive: index !== 4,
}));

describe("AppealTopicsPage", () => {
    it("shows ten topics a page and sorts them by a heading", async () => {
        mockApi("get", "/api/v1/appeal-topics", manyTopics);
        const { user } = renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics" });
        await screen.findByRole("table", { name: "Теми звернень" });
        expect(firstCells("Теми звернень")).toHaveLength(10);
        expect(firstCells("Теми звернень")[0]).toBe("Тема 1");

        await user.click(screen.getByRole("button", { name: "Порядок" }));
        await waitFor(() => expect(firstCells("Теми звернень")[0]).toBe("Тема 12"));

        await user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(firstCells("Теми звернень")[0]).toBe("Тема 1"));
        await user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(firstCells("Теми звернень")[0]).toBe("Тема 5"));
    });

    it("shows the rest of the topics on the second page", async () => {
        mockApi("get", "/api/v1/appeal-topics", manyTopics);
        renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics", url: "/admin/appeal-topics?page=2" });
        await screen.findByRole("table", { name: "Теми звернень" });

        expect(firstCells("Теми звернень")).toEqual(["Тема 11", "Тема 12"]);
    });

    it("adds a topic and says at the field that the name is taken", async () => {
        mockApi("get", "/api/v1/appeal-topics", []);
        mockApi("post", "/api/v1/appeal-topics", () => problem(409, "appeal_topic_taken", "Така тема вже є."));
        const { user } = renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics" });
        await user.click(await screen.findByRole("button", { name: "Нова тема" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByLabelText(/Назва/), "Благоустрій");
        await user.click(dialog.getByRole("button", { name: "Зберегти тему" }));

        expect(await dialog.findByText("Така тема вже є.")).toBeInTheDocument();
        expect(dialog.getByLabelText(/Назва/)).toHaveFocus();

        const created = mockApi("post", "/api/v1/appeal-topics", () => json({ id: "topic-9" }, 201));
        await user.click(dialog.getByRole("button", { name: "Зберегти тему" }));
        await waitFor(() => expect(created[0]?.body).toEqual({ name: "Благоустрій", sortOrder: 0 }));
    });

    it("deletes a topic only after a question", async () => {
        mockApi("get", "/api/v1/appeal-topics", [{ id: "topic-1", name: "Благоустрій", sortOrder: 10, isActive: true }]);
        const removed = mockApi("delete", "/api/v1/appeal-topics/{id}");
        const { user } = renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics" });
        await user.click(await screen.findByRole("button", { name: "Видалити тему «Благоустрій»" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Видалити тему?" }));
        expect(removed).toHaveLength(0);

        await user.click(dialog.getByRole("button", { name: "Видалити тему" }));

        await waitFor(() => expect(removed[0]?.path).toBe("/api/v1/appeal-topics/topic-1"));
    });
});

describe("NonWorkingDaysPage", () => {
    it("sorts the days by the day, not by its text", async () => {
        mockApi("get", "/api/v1/non-working-days", [
            { id: "day-1", day: "2026-12-25", name: "Різдво" },
            { id: "day-2", day: "2026-08-24", name: "День Незалежності" },
            { id: "day-3", day: "2025-12-31", name: "Перенесений вихідний" },
        ]);
        const { user } = renderPage(<NonWorkingDaysPage />, { path: "/admin/non-working-days" });
        await screen.findByRole("table", { name: "Неробочі дні" });

        await user.click(screen.getByRole("button", { name: "День" }));

        await waitFor(() => expect(firstCells("Неробочі дні")).toEqual(["31.12.2025", "24.08.2026", "25.12.2026"]));
    });

    it("changes the name of a day", async () => {
        mockApi("get", "/api/v1/non-working-days", [{ id: "day-1", day: "2026-08-24", name: "Свято" }]);
        const updated = mockApi("put", "/api/v1/non-working-days/{id}");
        const { user } = renderPage(<NonWorkingDaysPage />, { path: "/admin/non-working-days" });
        await user.click(await screen.findByRole("button", { name: /^Редагувати день/ }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.clear(dialog.getByLabelText(/Назва/));
        await user.type(dialog.getByLabelText(/Назва/), "День Незалежності");
        await user.click(dialog.getByRole("button", { name: "Зберегти неробочий день" }));

        await waitFor(() => expect(updated[0]?.body).toEqual({ day: "2026-08-24", name: "День Незалежності" }));
    });

    it("deletes a day after a question and shows a refusal", async () => {
        mockApi("get", "/api/v1/non-working-days", [{ id: "day-1", day: "2026-08-24", name: "День Незалежності" }]);
        mockApi("get", "/api/v1/auth/context", { ...makeAuthContext(), duties: [] });
        let isRefused = true;
        const removed = mockApi("delete", "/api/v1/non-working-days/{id}", () =>
            isRefused ? problem(409, "conflict", "День уже враховано у звіті.") : new Response(null, { status: 204 }),
        );
        const { user } = renderPage(<NonWorkingDaysPage />, { path: "/admin/non-working-days" });

        /**
         * Presses the button of the row and answers the question.
         * @param answer The button of the question.
         */
        async function remove(answer: string): Promise<void> {
            await user.click(await screen.findByRole("button", { name: "Видалити день 24.08.2026" }));
            const question = (await screen.findByRole("heading", { name: "Видалити неробочий день?" })).closest("dialog");
            await user.click(within(question as HTMLElement).getByRole("button", { name: answer }));
        }

        await remove("Скасувати");
        expect(removed).toHaveLength(0);
        await remove("Видалити неробочий день");
        expect(await screen.findByText("День уже враховано у звіті.")).toBeInTheDocument();
        isRefused = false;
        await remove("Видалити неробочий день");

        expect(await screen.findByText("Неробочий день видалено")).toBeInTheDocument();
        expect(removed).toHaveLength(2);
        await waitFor(() => expect(screen.getByRole("heading", { level: 1 })).toHaveFocus());
    });

    it("adds the first day from the empty list", async () => {
        mockApi("get", "/api/v1/non-working-days", []);
        const { user } = renderPage(<NonWorkingDaysPage />, { path: "/admin/non-working-days" });

        await user.click(await screen.findByRole("button", { name: "Додати день" }));

        expect(await screen.findByRole("dialog")).toBeInTheDocument();
    });
});
