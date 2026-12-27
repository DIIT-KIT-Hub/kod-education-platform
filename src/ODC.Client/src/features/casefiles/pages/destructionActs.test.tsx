import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { makeAct, makeCaseRow } from "@/features/casefiles/testing/helpers";
import { DestructionActEditorPage } from "./DestructionActEditorPage";
import { DestructionActPage } from "./DestructionActPage";
import { DestructionActsPage } from "./DestructionActsPage";

/**
 * Renders the page of an act.
 * @param act The act.
 * @returns The rendered page.
 */
function renderAct(act: Schemas["DestructionActDto"]) {
    mockApi("get", "/api/v1/destruction-acts/{id}", act);
    return renderPage(<DestructionActPage />, { path: "/case-files/acts/:id", url: "/case-files/acts/act-1" });
}

describe("DestructionActsPage", () => {
    it("shows the acts and those that wait for the person", async () => {
        const calls = mockApi(
            "get",
            "/api/v1/destruction-acts",
            makePage([
                {
                    id: "act-1",
                    name: "2026/3",
                    state: "Pending",
                    preparedAt: "2026-12-01T09:00:00Z",
                    preparedByName: "Діловод Дарина",
                    caseCount: 2,
                    documentCount: 14,
                    isApprovedByExpert: true,
                    isApprovedByHead: false,
                    expiresAt: null,
                },
            ]),
        );
        const { user } = renderPage(<DestructionActsPage />, { path: "/case-files/acts" });

        expect(await screen.findByRole("link", { name: "Акт 2026/3" })).toHaveAttribute("href", "/case-files/acts/act-1");
        expect(screen.getByText("1 / 2")).toBeInTheDocument();

        const keys = [
            ["Акт", "name"],
            ["Складено", "prepared"],
            ["Справ", "cases"],
            ["Документів", "documents"],
            ["Погоджень", "approvals"],
            ["Статус", "state"],
        ] as const;
        for (const [title, key] of keys) {
            await user.click(screen.getByRole("button", { name: title }));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
        }

        await user.click(screen.getByRole("button", { name: "Очікують на мене" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("AwaitingMe")).toBe("true"));

        await user.click(await screen.findByText("1 / 2"));
        expect(await navigatedTo()).toBe("/case-files/acts/act-1");
    });
});

describe("DestructionActEditorPage", () => {
    it("sends the chosen cases after a look at them, and never a held one", async () => {
        const list = mockApi(
            "get",
            "/api/v1/case-files",
            makePage([
                makeCaseRow({ state: "Closed", year: 2019, retainUntil: "2024-12-31" }),
                makeCaseRow({ id: "case-2", title: "Листування", state: "Closed", isHeld: true }),
            ]),
        );
        const prepared = mockApi("post", "/api/v1/destruction-acts", () => json({ id: "act-9" }, 201));
        const { user } = renderPage(<DestructionActEditorPage />, { path: "/case-files/acts/new" });

        expect(await screen.findByRole("checkbox", { name: /Листування/ })).toBeDisabled();
        expect(list[0]?.query.get("Kept")).toBe("true");
        expect(screen.getByRole("button", { name: "Перевірити акт" })).toBeDisabled();
        await user.click(screen.getByRole("checkbox", { name: /Накази з кадрових питань/ }));
        await user.click(screen.getByRole("button", { name: "Перевірити акт" }));

        expect(await screen.findByText("За цим актом документи знищать назавжди")).toBeInTheDocument();
        expect(prepared).toHaveLength(0);
        await user.type(screen.getByRole("textbox", { name: /^Примітка до акта/ }), "Перевірено");
        await user.click(screen.getByRole("button", { name: "Надіслати на погодження" }));

        expect(await navigatedTo()).toBe("/case-files/acts/act-9");
        expect(prepared[0]?.body).toEqual({ caseFileIds: ["case-1"], note: "Перевірено" });
    });
});

describe("DestructionActPage", () => {
    it("lets an approver approve in their part alone", async () => {
        const approved = mockApi("post", "/api/v1/destruction-acts/{id}/approvals", 204);
        const { user } = renderAct(makeAct({ canApproveAsExpert: true, canCancel: false }));

        await user.click(await screen.findByRole("button", { name: "Погодити як експерт" }));
        expect(screen.queryByRole("button", { name: "Погодити як керівник" })).not.toBeInTheDocument();
        expect(approved).toHaveLength(0);
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Погодити акт" }));

        await waitFor(() => expect(approved[0]?.body).toEqual({ as: "Expert" }));
    });

    it("refuses with a reason", async () => {
        const refused = mockApi("post", "/api/v1/destruction-acts/{id}/refusal", 204);
        const { user } = renderAct(makeAct({ canApproveAsHead: true }));

        await user.click(await screen.findByRole("button", { name: "Відхилити акт" }));
        const dialog = await screen.findByRole("dialog");
        await user.type(within(dialog).getByRole("textbox", { name: /^Причина/ }), "Справа ще потрібна");
        await user.click(within(dialog).getByRole("button", { name: "Відхилити акт" }));

        await waitFor(() => expect(refused[0]?.body).toEqual({ reason: "Справа ще потрібна" }));
    });

    it("destroys nothing until the number of the act is typed", async () => {
        const executed = mockApi("post", "/api/v1/destruction-acts/{id}/execution", 204);
        const { user } = renderAct(
            makeAct({
                state: "Approved",
                expertName: "Експерт Євген",
                expertApprovedAt: "2026-12-02T09:00:00Z",
                headName: "Керівник Кирило",
                headApprovedAt: "2026-12-03T09:00:00Z",
                expiresAt: "2027-01-02T09:00:00Z",
                canExecute: true,
            }),
        );

        await user.click(await screen.findByRole("button", { name: "Знищити документи" }));
        const dialog = await screen.findByRole("dialog");
        const number = within(dialog).getByRole("textbox", { name: /^Введіть номер акта/ });
        await user.type(number, "2026/4");
        await user.click(within(dialog).getByRole("button", { name: "Знищити назавжди" }));
        expect(await within(dialog).findByText(/Номер не збігається/)).toBeInTheDocument();
        expect(executed).toHaveLength(0);
        expect(number).toHaveFocus();

        // A closed window forgets the number.
        await user.click(within(dialog).getByRole("button", { name: "Скасувати" }));
        await user.click(screen.getByRole("button", { name: "Знищити документи" }));
        expect(number).toHaveValue("");
        await user.type(number, "2026/3");
        await user.click(within(dialog).getByRole("button", { name: "Знищити назавжди" }));
        await waitFor(() => expect(executed[0]?.body).toEqual({ number: "2026/3" }));
    });

    it("shows how far the destruction went", async () => {
        const [listed] = makeAct().cases;
        renderAct(makeAct({ state: "Executing", canCancel: false, cases: listed ? [{ ...listed, remainingCount: 1 }] : [] }));

        expect(await screen.findByText(/Знищено 2 з 3/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скасувати акт" })).not.toBeInTheDocument();
    });

    it("pages the cases by ten and sorts them all, not only those in sight", async () => {
        const [listed] = makeAct().cases;
        const cases = Array.from({ length: 12 }, (_, index) => ({
            ...(listed as Schemas["DestructionActCaseDto"]),
            caseFileId: `case-${index + 1}`,
            title: `Справа ${index + 1}`,
            documentCount: index + 1,
        }));
        const { user } = renderAct(makeAct({ cases }));

        const table = await screen.findByRole("table", { name: "Справи акта" });
        expect(within(table).getAllByRole("link", { name: /^Справа / })).toHaveLength(10);
        expect(within(table).queryByRole("link", { name: "Справа 12" })).not.toBeInTheDocument();

        const documents = within(table).getByRole("button", { name: "Документів" });
        await user.click(documents);
        await user.click(documents);

        await waitFor(() => expect(within(table).getAllByRole("link", { name: /^Справа / })[0]).toHaveTextContent("Справа 12"));

        const [first] = within(table).getAllByRole("link", { name: /^Справа / });
        await user.click(within(first?.closest("tr") as HTMLElement).getByText("12"));
        expect(await navigatedTo()).toBe("/case-files/case-12");
    });

    it("reads the act again when it has changed meanwhile", async () => {
        mockApi("post", "/api/v1/destruction-acts/{id}/cancellation", () => problem(409, "destruction_act_changed", "Акт уже змінено."));
        const { user } = renderAct(makeAct());
        const cancel = await screen.findByRole("button", { name: "Скасувати акт" });
        // Somebody refused the act after the page had read it.
        const calls = mockApi("get", "/api/v1/destruction-acts/{id}", makeAct({ state: "Refused", canCancel: false }));

        await user.click(cancel);
        const question = (await screen.findByRole("heading", { name: /^Скасувати акт .+\?$/ })).closest("dialog") as HTMLElement;
        await user.click(within(question).getByRole("button", { name: "Скасувати акт" }));

        expect(await screen.findByText("Акт уже змінено.")).toBeInTheDocument();
        await waitFor(() => expect(calls.length).toBeGreaterThan(0));
    });
});
