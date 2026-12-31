import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeCounterparty } from "@/features/counterparties/testing/helpers";
import { CounterpartyEditorPage } from "./CounterpartyEditorPage";

/**
 * Renders the form of a new counterparty.
 * @returns The rendered page.
 */
function renderNew() {
    return renderPage(<CounterpartyEditorPage />, { path: "/counterparties/new" });
}

describe("CounterpartyEditorPage", () => {
    it("moves the focus to the first field that is wrong and sends nothing", async () => {
        const calls = mockApi("post", "/api/v1/counterparties", { id: "cp-9" });
        const { user } = renderNew();
        const code = await screen.findByRole("textbox", { name: /Код ЄДРПОУ/ });

        await user.type(code, "12345679");
        await user.type(screen.getByRole("textbox", { name: /Повна назва/ }), "ТОВ «Приклад»");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Неправильний код ЄДРПОУ: контрольна цифра не збігається.")).toBeInTheDocument();
        await waitFor(() => expect(code).toHaveFocus());
        expect(calls).toHaveLength(0);
    });

    it("moves the focus to a contact without a name", async () => {
        const calls = mockApi("post", "/api/v1/counterparties", { id: "cp-9" });
        const { user } = renderNew();
        await user.type(await screen.findByRole("textbox", { name: /Код ЄДРПОУ/ }), "12345678");
        await user.type(screen.getByRole("textbox", { name: /Повна назва/ }), "ТОВ «Приклад»");
        await user.click(screen.getByRole("button", { name: "Додати контактну особу" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вкажіть ім'я контактної особи.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: /Повне ім'я/ })).toHaveFocus());
        expect(calls).toHaveLength(0);
    });

    it("creates a person without a number", async () => {
        const calls = mockApi("post", "/api/v1/counterparties", { id: "cp-9" });
        const { user } = renderNew();
        await screen.findByRole("textbox", { name: /Код ЄДРПОУ/ });

        await chooseOption(user, "Вид контрагента", "Фізична особа");
        await user.type(screen.getByRole("textbox", { name: /Повна назва/ }), "Коваль Ірина");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await navigatedTo()).toBe("/counterparties/cp-9");
        expect(calls[0]?.body).toEqual({
            kind: "Individual",
            name: "Коваль Ірина",
            shortName: null,
            code: null,
            address: null,
            note: null,
            contacts: [],
        });
    });

    it("shows at the code that another counterparty has it", async () => {
        mockApi("get", "/api/v1/counterparties/{id}", makeCounterparty());
        const calls = mockApi("put", "/api/v1/counterparties/{id}", () => problem(409, "counterparty_code_taken", "Такий код уже є."));
        const { user } = renderPage(<CounterpartyEditorPage />, { path: "/counterparties/:id/edit", url: "/counterparties/cp-1/edit" });

        await user.type(await screen.findByRole("textbox", { name: /Коротка назва/ }), " 2");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Такий код уже є.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: /Код ЄДРПОУ/ })).toHaveFocus());
        expect(calls[0]?.body).toMatchObject({
            shortName: "Приклад 2",
            contacts: [{ fullName: "Коваль Ірина", position: "Бухгалтер" }],
            revision: "1",
        });
    });
});
