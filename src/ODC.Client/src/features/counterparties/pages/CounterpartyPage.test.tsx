import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCounterparty } from "@/features/counterparties/testing/helpers";
import { CounterpartyPage } from "./CounterpartyPage";

/**
 * Renders the card of the counterparty `cp-1`.
 * @param counterparty The counterparty.
 * @param permissions The permissions of the user (every one by default).
 * @returns The rendered page.
 */
function renderCard(counterparty: Schemas["CounterpartyDetailsDto"], permissions?: string[]) {
    mockApi("get", "/api/v1/counterparties/{id}", counterparty);
    return renderPage(<CounterpartyPage />, {
        path: "/counterparties/:id",
        url: "/counterparties/cp-1",
        ...(permissions ? { user: makeUser({ permissions }) } : {}),
    });
}

describe("CounterpartyPage", () => {
    it("shows the details and the people", async () => {
        renderCard(makeCounterparty());

        expect(await screen.findByRole("heading", { level: 1, name: "ТОВ «Приклад»" })).toBeInTheDocument();
        expect(screen.getByText("Код ЄДРПОУ").nextElementSibling).toHaveTextContent("12345678");
        expect(screen.getByText("Коваль Ірина")).toBeInTheDocument();
        expect(screen.getByText("iryna@example.com")).toBeInTheDocument();
        expect(screen.getByText("+380 (44) 000-00-00")).toBeInTheDocument();
        expect(within(screen.getByRole("table", { name: "Контактні особи" })).queryByRole("link")).not.toBeInTheDocument();
    });

    it("shows the documents that name it on a tab of their own, the archived ones apart", async () => {
        const calls = mockApi("get", "/api/v1/counterparties/{id}/documents", makePage([]));
        const { user } = renderCard(makeCounterparty());

        await user.click(await screen.findByRole("link", { name: "Документи" }));
        expect(await screen.findByText("Документів із цим контрагентом немає")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Архівні" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("archive")).toBe("true"));
    });

    it("shows ten people at a time and sorts them", async () => {
        const [person] = makeCounterparty().contacts;
        const contacts = Array.from({ length: 11 }, (_, index) => ({
            ...(person as Schemas["CounterpartyContactDto"]),
            id: `contact-${index + 1}`,
            fullName: `Особа ${index + 1}`,
            position: index === 10 ? "Аудитор" : "Менеджер",
        }));
        const { user } = renderCard(makeCounterparty({ contacts }));

        const table = await screen.findByRole("table", { name: "Контактні особи" });
        expect(within(table).queryByText("Особа 11")).not.toBeInTheDocument();
        await user.click(within(table).getByRole("button", { name: "Посада" }));
        expect(await within(table).findByText("Особа 11")).toBeInTheDocument();
        expect(within(table).queryByText("Особа 10")).not.toBeInTheDocument();
    });

    it("has no tab of documents for whoever sees none", async () => {
        renderCard(makeCounterparty(), [Permissions.counterpartiesManage]);

        await screen.findByRole("heading", { level: 1, name: "ТОВ «Приклад»" });
        expect(screen.queryByRole("link", { name: "Документи" })).not.toBeInTheDocument();
    });

    it("offers no changes to a reader and no deletion of one in use", async () => {
        const reader = renderCard(makeCounterparty({ canManage: false, canDelete: false }));
        await screen.findByRole("heading", { level: 1, name: "ТОВ «Приклад»" });
        expect(screen.queryByRole("link", { name: "Редагувати" })).not.toBeInTheDocument();
        reader.unmount();

        renderCard(makeCounterparty({ canDelete: false }));
        expect(await screen.findByRole("link", { name: "Редагувати" })).toHaveAttribute("href", "/counterparties/cp-1/edit");
        expect(screen.queryByRole("button", { name: "Видалити" })).not.toBeInTheDocument();
    });

    it("makes it inactive after a confirmation", async () => {
        const calls = mockApi("put", "/api/v1/counterparties/{id}/status", 204);
        const { user } = renderCard(makeCounterparty());

        await user.click(await screen.findByRole("button", { name: "Зробити неактивним" }));
        expect(calls).toHaveLength(0);
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Зробити неактивним" }));

        await waitFor(() => expect(calls[0]?.body).toEqual({ isActive: false }));
    });

    it("deletes it after a confirmation and returns to the directory", async () => {
        const calls = mockApi("delete", "/api/v1/counterparties/{id}", 204);
        const { user } = renderCard(makeCounterparty());

        await user.click(await screen.findByRole("button", { name: "Видалити" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Видалити" }));

        expect(await navigatedTo()).toBe("/counterparties");
        expect(calls).toHaveLength(1);
    });

    it("says when there is no such counterparty", async () => {
        mockApi("get", "/api/v1/counterparties/{id}", () => problem(404, "not_found"));
        renderPage(<CounterpartyPage />, { path: "/counterparties/:id", url: "/counterparties/cp-9" });

        expect(await screen.findByText("Контрагента не знайдено")).toBeInTheDocument();
    });
});
