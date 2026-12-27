import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { ContractCard } from "./ContractCard";
import { SupplementNotice } from "./SupplementNotice";
import { makeContract, makeTerms } from "./testing";

/** A completed supplementary agreement nobody has carried over yet. */
const supplement: Schemas["ContractSupplementDto"] = { id: "doc-2", registrationNumber: "2026/000012", title: "Додаткова угода про суму" };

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

describe("ContractCard", () => {
    it("shows the terms, the state and the documents made to the contract", async () => {
        renderCard(
            makeContract({
                state: "Expiring",
                terms: makeTerms({ prolongation: "Automatic", prolongationMonths: 12, noticeDays: 30, noticeOn: "2027-12-01" }),
                related: [
                    {
                        id: "doc-3",
                        registrationNumber: "2026/000020",
                        title: "Акт за січень",
                        kind: "ActTo",
                        status: "Signed",
                        completedAt: "2026-02-03T10:00:00Z",
                    },
                ],
            }),
        );

        expect(await screen.findByText("Скоро закінчується")).toBeInTheDocument();
        expect(screen.getByText("Постачання паперу")).toBeInTheDocument();
        expect(screen.getByText(/12\s500,50.*з ПДВ/)).toBeInTheDocument();
        expect(screen.getByText("автоматично, щоразу на 12 міс.")).toBeInTheDocument();
        expect(screen.getByText("01.12.2027")).toBeInTheDocument();
        expect(screen.getByText("Має акт")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Акт за січень" })).toHaveAttribute("href", "/documents/doc-3");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows ten related documents and ten changes at a time", async () => {
        const { user } = renderCard(
            makeContract({
                related: Array.from({ length: 11 }, (_, index) => ({
                    id: `act-${index + 1}`,
                    registrationNumber: `2026/0001${index + 10}`,
                    title: `Акт ${index + 1}`,
                    kind: "ActTo" as const,
                    status: "Signed" as const,
                    completedAt: "2026-02-03T10:00:00Z",
                })),
                changes: Array.from({ length: 11 }, (_, index) => ({
                    changedAt: `2026-02-${index + 10}T10:00:00Z`,
                    changedBy: `Особа ${index + 1}`,
                    basis: null,
                    fields: [{ field: "Notes" as const, before: null, after: null }],
                })),
            }),
        );

        expect(await screen.findByRole("link", { name: "Акт 10" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Акт 11" })).not.toBeInTheDocument();
        expect(screen.queryByText("Особа 11")).not.toBeInTheDocument();

        const [documents, changes] = screen.getAllByRole("button", { name: "Наступна сторінка" });
        await user.click(documents as HTMLElement);
        expect(await screen.findByRole("link", { name: "Акт 11" })).toBeInTheDocument();
        expect(screen.queryByText("Особа 11")).not.toBeInTheDocument();
        await user.click(changes as HTMLElement);
        expect(await screen.findByText("Особа 11")).toBeInTheDocument();
    });

    it("tells what changed, who did it and on what basis", async () => {
        renderCard(
            makeContract({
                changes: [
                    {
                        changedAt: "2026-03-01T10:00:00Z",
                        changedBy: "Коваленко Марія",
                        basis: supplement,
                        fields: [
                            { field: "EndsOn", before: "2026-12-31", after: "2027-12-31" },
                            { field: "Notes", before: null, after: null },
                        ],
                    },
                    {
                        changedAt: "2026-02-01T10:00:00Z",
                        changedBy: null,
                        basis: null,
                        fields: [{ field: "EndsOn", before: "2025-12-31", after: "2026-12-31" }],
                    },
                ],
            }),
        );

        expect(await screen.findByText("Діє до: 31.12.2026 → 31.12.2027")).toBeInTheDocument();
        expect(screen.getByText("Нотатки: змінено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "На підставі додаткової угоди № 2026/000012" })).toHaveAttribute(
            "href",
            "/documents/doc-2",
        );
        expect(screen.getByText("Кабінет продовжив договір автоматично")).toBeInTheDocument();
    });

    it("changes the terms of the card as it was shown", async () => {
        const saved = mockApi("put", "/api/v1/documents/{id}/contract", 204);
        const { user, read } = renderCard(makeContract({ canEdit: true }));

        await user.click(await screen.findByRole("button", { name: "Змінити умови" }));
        const dialog = within(await screen.findByRole("dialog"));
        const subject = dialog.getByRole("textbox", { name: /Предмет договору/ });
        await user.clear(subject);
        await user.click(dialog.getByRole("button", { name: "Зберегти умови" }));
        expect(dialog.getByText("Вкажіть предмет договору.")).toBeInTheDocument();
        expect(subject).toHaveFocus();
        expect(saved).toHaveLength(0);

        await user.type(subject, "Постачання паперу й тонера");
        await user.click(dialog.getByRole("button", { name: "Зберегти умови" }));

        expect(await screen.findByText("Умови договору збережено")).toBeInTheDocument();
        expect(saved[0]?.body).toMatchObject({
            subject: "Постачання паперу й тонера",
            amount: 12500.5,
            shownChangedAt: "2026-02-01T10:00:00Z",
            basisId: null,
        });
        await waitFor(() => expect(read.length).toBeGreaterThan(1));
    });

    it("offers to carry a completed supplement over without who keeps the contract", async () => {
        const saved = mockApi("put", "/api/v1/documents/{id}/contract", 204);
        const { user } = renderCard(makeContract({ supplements: [supplement] }));

        expect(await screen.findByText("Додаткову угоду № 2026/000012 укладено")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Оновити умови договору" }));
        const dialog = within(await screen.findByRole("dialog"));
        expect(dialog.queryByText("Відповідальний підрозділ")).not.toBeInTheDocument();
        expect(dialog.queryByText("Нотатки")).not.toBeInTheDocument();
        const amount = dialog.getByRole("textbox", { name: /Сума/ });
        await user.clear(amount);
        await user.type(amount, "20 000");
        await user.click(dialog.getByRole("button", { name: "Зберегти умови" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.body).toMatchObject({ amount: 20000, basisId: "doc-2", responsibleId: "u-2", unitId: "unit-1" });
    });

    it("shows the card anew when somebody else has changed it", async () => {
        mockApi("put", "/api/v1/documents/{id}/contract", problem(409, "contract_changed", "Умови договору щойно змінено."));
        const { user, read } = renderCard(makeContract({ canEdit: true }));

        await user.click(await screen.findByRole("button", { name: "Змінити умови" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Зберегти умови" }));

        expect(await screen.findByText("Умови договору щойно змінено.")).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        await waitFor(() => expect(read.length).toBeGreaterThan(1));
    });

    it("terminates a contract with a reason only", async () => {
        const closed = mockApi("post", "/api/v1/documents/{id}/contract/termination", 204);
        const { user } = renderCard(makeContract({ canClose: true }));

        await user.click(await screen.findByRole("button", { name: "Позначити розірваним" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Позначити розірваним" }));
        expect(dialog.getByText("Вкажіть причину розірвання.")).toBeInTheDocument();
        expect(closed).toHaveLength(0);

        await user.type(dialog.getByRole("textbox", { name: /Причина/ }), "За згодою сторін");
        await user.click(dialog.getByRole("button", { name: "Позначити розірваним" }));

        expect(await screen.findByText("Договір позначено розірваним")).toBeInTheDocument();
        expect(closed[0]?.body).toMatchObject({ reason: "За згодою сторін", shownChangedAt: "2026-02-01T10:00:00Z" });
    });

    it("shows nothing to a reader when there are no terms", async () => {
        const { read } = renderCard(makeContract({ terms: null, state: null, changedAt: null }));

        await waitFor(() => expect(read).toHaveLength(1));
        await waitFor(() => expect(screen.queryByText("Умови договору")).not.toBeInTheDocument());
    });
});

describe("SupplementNotice", () => {
    it("leads to the contract whoever may change it, and only for an agreement not carried over yet", async () => {
        mockApi("get", "/api/v1/documents/{id}/contract", makeContract({ supplements: [supplement] }));
        renderPage(
            <>
                <SupplementNotice supplementId="doc-2" contractId="doc-1" />
                <SupplementNotice supplementId="doc-4" contractId="doc-1" />
            </>,
            { path: "/documents/doc-2" },
        );

        const link = await screen.findByRole("link", { name: "Оновити умови договору" });
        expect(link).toHaveAttribute("href", "/documents/doc-1#contract");
    });
});
