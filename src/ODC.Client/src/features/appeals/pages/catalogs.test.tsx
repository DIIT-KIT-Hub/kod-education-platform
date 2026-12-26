import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { AppealTopicsPage } from "./AppealTopicsPage";
import { NonWorkingDaysPage } from "./NonWorkingDaysPage";

describe("AppealTopicsPage", () => {
    it("adds a topic and says at the field that the name is taken", async () => {
        mockApi("get", "/api/v1/appeal-topics", []);
        mockApi("post", "/api/v1/appeal-topics", () => problem(409, "appeal_topic_taken", "Така тематика вже є."));
        const { user } = renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics" });
        await user.click(await screen.findByRole("button", { name: "Нова тематика" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByLabelText(/Назва/), "Благоустрій");
        await user.click(dialog.getByRole("button", { name: "Зберегти тематику" }));

        expect(await dialog.findByText("Така тематика вже є.")).toBeInTheDocument();
        expect(dialog.getByLabelText(/Назва/)).toHaveFocus();

        const created = mockApi("post", "/api/v1/appeal-topics", () => json({ id: "topic-9" }, 201));
        await user.click(dialog.getByRole("button", { name: "Зберегти тематику" }));
        await waitFor(() => expect(created[0]?.body).toEqual({ name: "Благоустрій", sortOrder: 0 }));
    });

    it("deletes a topic only after a question", async () => {
        mockApi("get", "/api/v1/appeal-topics", [{ id: "topic-1", name: "Благоустрій", sortOrder: 10, isActive: true }]);
        const removed = mockApi("delete", "/api/v1/appeal-topics/{id}");
        const { user } = renderPage(<AppealTopicsPage />, { path: "/admin/appeal-topics" });
        await user.click(await screen.findByRole("button", { name: "Видалити тематику «Благоустрій»" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Видалити тематику?" }));
        expect(removed).toHaveLength(0);

        await user.click(dialog.getByRole("button", { name: "Видалити тематику" }));

        await waitFor(() => expect(removed[0]?.path).toBe("/api/v1/appeal-topics/topic-1"));
    });
});

describe("NonWorkingDaysPage", () => {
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
});
