import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { makeAuthContext, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeAppeal, makeAppealDocument, makeAppealOptions, noAppealRights } from "@/features/appeals/testing/helpers";
import { AppealPage } from "./AppealPage";

/**
 * Opens an appeal.
 * @param appeal The appeal the server answers.
 * @returns The rendered page and the requests for the appeal.
 */
function renderAppeal(appeal: Schemas["AppealDto"]) {
    const calls = mockApi("get", "/api/v1/appeals/{id}", appeal);
    mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
    // Every saved change reads the person's duties again.
    mockApi("get", "/api/v1/auth/context", { ...makeAuthContext(), duties: ["appeals"] });
    return { calls, ...renderPage(<AppealPage />, { path: "/appeals/:id", url: "/appeals/appeal-1" }) };
}

describe("AppealPage", () => {
    it("shows the facts, the applicant, the documents and the history", async () => {
        renderAppeal(
            makeAppeal({ answer: makeAppealDocument(), files: [makeAppealDocument({ id: "document-2", title: null, canOpen: false })] }),
        );

        expect(await screen.findByRole("heading", { level: 1, name: "Ремонт тротуару" })).toBeInTheDocument();
        expect(screen.getAllByText("ЗА-2026/5").length).toBeGreaterThan(0);
        expect(screen.getByText("Заявник Перший")).toBeInTheDocument();
        expect(screen.getByText("Просить полагодити тротуар.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відповідь заявнику" })).toHaveAttribute("href", "/documents/document-1");
        expect(screen.getByText("Документ Вам недоступний")).toBeInTheDocument();
        expect(screen.getByText("Звернення зареєстровано")).toBeInTheDocument();
    });

    it("offers nothing to a reader and keeps the applicant hidden", async () => {
        renderAppeal(makeAppeal({ rights: noAppealRights, applicant: null, summary: null, isApplicantHidden: true }));

        expect(await screen.findByText("Дані заявника приховано")).toBeInTheDocument();
        for (const name of ["Призначити виконавця", "Закрити звернення", "Продовжити строк", "Обрати документ", "Додати документ"]) {
            expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
        }
    });

    it("assigns a unit and takes the appeal under control", async () => {
        const assigned = mockApi("put", "/api/v1/appeals/{id}/assignment");
        const { user, calls, queryClient } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Призначити виконавця" }));
        const dialog = within(await screen.findByRole("dialog"));

        await user.click(dialog.getByRole("checkbox", { name: /Взяти на контроль/ }));
        await user.click(dialog.getByRole("button", { name: "Зберегти призначення" }));

        await waitFor(() =>
            expect(assigned[0]?.body).toEqual({ unitId: "unit-2", executorId: null, isControlled: true, note: null, revision: 3 }),
        );
        await waitFor(() => expect(calls.length).toBeGreaterThan(1));
        expect(await screen.findByText("Призначення збережено")).toBeInTheDocument();
        // The appeal may have been the person's own: the menu follows without a reload.
        await waitFor(() => expect(queryClient.getQueryData(authContextQuery.queryKey)?.duties).toEqual(["appeals"]));
    });

    it("closes an appeal without a document only with the way it was answered", async () => {
        const closed = mockApi("post", "/api/v1/appeals/{id}/closing");
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Закрити звернення" }));
        const dialog = within(await screen.findByRole("dialog"));
        await chooseOption(user, "Підсумок розгляду", "Надано роз'яснення");
        await user.click(dialog.getByRole("button", { name: "Закрити звернення" }));
        expect(await dialog.findByText("Опишіть, як заявнику надали відповідь.")).toBeInTheDocument();
        expect(closed).toHaveLength(0);

        await user.type(dialog.getByLabelText(/Як надали відповідь/), "Телефоном");
        await user.click(dialog.getByRole("button", { name: "Закрити звернення" }));

        await waitFor(() => expect(closed[0]?.body).toMatchObject({ outcome: "Explained", note: "Телефоном", revision: 3 }));
    });

    it("chooses the answer among the documents", async () => {
        const linked = mockApi("put", "/api/v1/appeals/{id}/answer");
        const searches = mockApi("get", "/api/v1/documents", {
            items: [{ id: "document-5", title: "Відповідь про тротуар", registrationNumber: "2026/000020", status: "Draft" }],
            page: 1,
            pageSize: 10,
            totalCount: 1,
        });
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Обрати документ" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("searchbox"), "тротуар");
        await user.click(await dialog.findByRole("button", { name: /Відповідь про тротуар/ }));
        await user.click(dialog.getByRole("button", { name: "Обрати документ" }));

        await waitFor(() => expect(linked[0]?.body).toEqual({ documentId: "document-5", revision: 3 }));
        expect(searches[0]?.query.get("Search")).toBe("тротуар");
    });

    it("erases the applicant's data only after a question", async () => {
        const erased = mockApi("post", "/api/v1/appeals/{id}/erasure");
        const { user } = renderAppeal(makeAppeal({ state: "Closed", outcome: "Satisfied", rights: { ...noAppealRights, canErase: true } }));
        await user.click(await screen.findByRole("button", { name: "Видалити персональні дані" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Видалити персональні дані?" }));
        expect(erased).toHaveLength(0);

        await user.click(dialog.getByRole("button", { name: "Видалити персональні дані" }));

        await waitFor(() => expect(erased[0]?.body).toEqual({ revision: 3 }));
    });

    it("reads the appeal again when somebody else changed it", async () => {
        mockApi("post", "/api/v1/appeals/{id}/reopening", () => problem(409, "concurrency", "Звернення змінили. Перегляньте його знову."));
        const { user, calls } = renderAppeal(
            makeAppeal({ state: "Closed", outcome: "Satisfied", rights: { ...noAppealRights, canReopen: true } }),
        );
        await user.click(await screen.findByRole("button", { name: "Повернути до роботи" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByLabelText(/Причина/), "Нові обставини");
        await user.click(dialog.getByRole("button", { name: "Повернути до роботи" }));

        expect(await screen.findByText("Звернення змінили. Перегляньте його знову.")).toBeInTheDocument();
        await waitFor(() => expect(calls.length).toBeGreaterThan(1));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("says so when the appeal is not there", async () => {
        mockApi("get", "/api/v1/appeals/{id}", () => problem(404, "not_found"));
        renderPage(<AppealPage />, { path: "/appeals/:id", url: "/appeals/appeal-1" });

        expect(await screen.findByText("Звернення не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До звернень громадян" })).toHaveAttribute("href", "/appeals");
    });
});
