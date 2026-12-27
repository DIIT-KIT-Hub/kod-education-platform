import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { ContractCard } from "./ContractCard";
import { makeContract, makeDisagreements } from "./testing";

/** A protocol of disagreements on its route. */
const protocol: Schemas["ContractRelatedDto"] = {
    id: "doc-5",
    registrationNumber: "2026/000031",
    title: "Протокол щодо ціни",
    kind: "DisagreementsTo",
    status: "InSigning",
    completedAt: null,
};

/** Unsettled disagreements with that protocol. */
const raised = makeDisagreements({ state: "Raised", since: "2026-02-05T10:00:00Z", protocols: [protocol] });

/**
 * Renders the section of the document `doc-1`.
 * @param contract What the server answers.
 * @returns The page with the recorded readings.
 */
function renderCard(contract: Schemas["ContractDto"]) {
    mockApi("get", "/api/v1/contracts/units", []);
    const read = mockApi("get", "/api/v1/documents/{id}/contract", contract);
    return { read, ...renderPage(<ContractCard documentId="doc-1" />, { path: "/documents/doc-1" }) };
}

describe("the disagreements on a contract", () => {
    it("show their state and the protocols, and a reader may only read them", async () => {
        renderCard(makeContract({ disagreements: raised }));

        expect(await screen.findByText("Є розбіжності")).toBeInTheDocument();
        expect(screen.getByText("Має протокол розбіжностей")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Протокол щодо ціни" })).toHaveAttribute("href", "/documents/doc-5");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Створити протокол розбіжностей" })).not.toBeInTheDocument();
    });

    it("show ten protocols at a time", async () => {
        const protocols = Array.from({ length: 11 }, (_, index) => ({ ...protocol, id: `p-${index + 1}`, title: `Протокол ${index + 1}` }));
        const { user } = renderCard(makeContract({ disagreements: { ...raised, protocols } }));

        expect(await screen.findByRole("link", { name: "Протокол 10" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Протокол 11" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(await screen.findByRole("link", { name: "Протокол 11" })).toBeInTheDocument();
    });

    it("are left out when there is nothing to read and nothing to do", async () => {
        renderCard(makeContract());

        expect(await screen.findByText("Постачання паперу")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Розбіжності" })).not.toBeInTheDocument();
    });

    it("show without the terms too, and offer the settlement only while something is unsettled", async () => {
        renderCard(makeContract({ terms: null, state: null, changedAt: null, disagreements: { ...raised, canAddProtocol: true } }));

        expect(await screen.findByRole("link", { name: "Створити протокол розбіжностей" })).toHaveAttribute("href", "/documents/new");
        expect(screen.getByRole("link", { name: "Створити протокол узгодження" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати нотатку" })).not.toBeInTheDocument();
    });

    it("take a note, kept with the card as it was shown", async () => {
        const saved = mockApi("put", "/api/v1/documents/{id}/contract/disagreement-note", 204);
        const { user } = renderCard(makeContract({ disagreements: { ...raised, canNote: true } }));

        await user.click(await screen.findByRole("button", { name: "Додати нотатку" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox", { name: "Нотатка" }), " Чекаємо відповіді ");
        await user.click(dialog.getByRole("button", { name: "Зберегти нотатку" }));

        expect(await screen.findByText("Нотатку збережено")).toBeInTheDocument();
        expect(saved[0]?.body).toEqual({ note: "Чекаємо відповіді", shownChangedAt: "2026-02-01T10:00:00Z" });
    });

    it("close the note and read the card again when it changed meanwhile", async () => {
        mockApi(
            "put",
            "/api/v1/documents/{id}/contract/disagreement-note",
            problem(409, "contract_changed", "Умови договору щойно змінено."),
        );
        const { read, user } = renderCard(makeContract({ disagreements: { ...raised, canNote: true, note: "Стара" } }));

        await user.click(await screen.findByRole("button", { name: "Змінити нотатку" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Зберегти нотатку" }));

        expect(await screen.findByText("Умови договору щойно змінено.")).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        await waitFor(() => expect(read.length).toBeGreaterThan(1));
    });

    it("ask whoever closes the contract to confirm it", async () => {
        const closed = mockApi("post", "/api/v1/documents/{id}/contract/completion", 204);
        const { user } = renderCard(makeContract({ canClose: true, disagreements: raised }));

        await user.click(await screen.findByRole("button", { name: "Позначити виконаним" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Позначити виконаним" }));
        expect(dialog.getByText("Підтвердьте, що договір треба закрити.")).toBeInTheDocument();
        expect(closed).toHaveLength(0);

        await user.click(dialog.getByRole("checkbox", { name: "Позначити договір попри розбіжності" }));
        await user.click(dialog.getByRole("button", { name: "Позначити виконаним" }));
        expect(await screen.findByText("Договір позначено виконаним")).toBeInTheDocument();
        expect(closed).toHaveLength(1);
    });

    it("ask nothing once they are settled", async () => {
        const settled = makeDisagreements({ ...raised, state: "Settled", protocols: [{ ...protocol, status: "Signed" }] });
        const { user } = renderCard(makeContract({ canClose: true, disagreements: settled }));

        expect(await screen.findByText("Розбіжності врегульовано")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Позначити виконаним" }));
        expect(within(await screen.findByRole("dialog")).queryByRole("checkbox")).not.toBeInTheDocument();
    });
});
