import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { useDocumentSelection } from "@/features/documents/hooks/useDocumentSelection";
import { makeAwaitingRow } from "@/features/documents/testing/helpers";
import { SelectDocument } from "./SelectDocument";
import { SelectionBar } from "./SelectionBar";

/**
 * A register of rows with their check boxes and the bar.
 * @param props The props.
 * @param props.rows The rows.
 * @returns The register.
 */
function Register({ rows }: { readonly rows: Schemas["DocumentListItemDto"][] }) {
    const selection = useDocumentSelection(rows);
    return (
        <>
            <SelectionBar rows={rows} selection={selection} />
            {rows.map((item) => (
                <SelectDocument key={item.id} item={item} selection={selection} />
            ))}
        </>
    );
}

/** Finds the check box of a document. */
const box = (id: string) => screen.getByRole("checkbox", { name: `Вибрати документ «Наказ ${id}»` });

describe("SelectionBar", () => {
    it("offers the action every chosen document allows, and none for different ones", async () => {
        const rows = [
            makeAwaitingRow("a"),
            makeAwaitingRow("b", { awaitedRole: "Approve" }),
            makeAwaitingRow("c", { awaitedRole: "Acknowledge" }),
            makeAwaitingRow("d", { canAct: false }),
        ];
        const { user } = renderPage(<Register rows={rows} />);
        await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" });
        expect(screen.queryByRole("checkbox", { name: /Наказ d/ })).not.toBeInTheDocument();

        await user.click(box("a"));
        expect(screen.getByText("Вибрано: 1 з 50")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Підписати вибрані" })).toBeInTheDocument();

        await user.click(box("b"));
        expect(screen.queryByRole("button", { name: /вибрані$/ })).not.toBeInTheDocument();
        expect(screen.getByText(/Вибрані документи потребують різних дій/)).toBeInTheDocument();

        await user.click(box("a"));
        expect(screen.getByRole("button", { name: "Погодити вибрані" })).toBeInTheDocument();
        await user.click(box("b"));
        await user.click(box("c"));
        expect(screen.getByRole("button", { name: "Ознайомитися з вибраними" })).toBeInTheDocument();
    });

    it("chooses the whole page from the keyboard and lets it go", async () => {
        const { user } = renderPage(<Register rows={[makeAwaitingRow("a"), makeAwaitingRow("b")]} />);
        const all = await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" });
        all.focus();
        await user.keyboard(" ");
        expect(box("a")).toBeChecked();
        expect(box("b")).toBeChecked();

        await user.click(screen.getByRole("button", { name: "Зняти вибір" }));
        expect(box("a")).not.toBeChecked();
        expect(all).not.toBeChecked();
    });

    it("takes fifty documents at most", async () => {
        const rows = Array.from({ length: 51 }, (_, index) => makeAwaitingRow(`n${index}`));
        const { user } = renderPage(<Register rows={rows} />);
        await user.click(await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" }));

        expect(screen.getByText("Вибрано: 50 з 50")).toBeInTheDocument();
        expect(box("n50")).toBeDisabled();
        expect(box("n49")).toBeEnabled();
    });

    it("approves the chosen documents one by one under one comment and says which was refused", async () => {
        const rows = ["a", "b", "c"].map((id) =>
            makeAwaitingRow(id, { awaitedRole: "Approve", submittedAt: `2026-11-0${id === "a" ? 1 : 2}T08:00:00Z` }),
        );
        let refused = true;
        const calls = mockApi("post", "/api/v1/documents/{id}/approval", (_, { id }) =>
            id === "b" && refused
                ? problem(409, "document_changed", "Документ змінили й надіслали ще раз.")
                : new Response(null, { status: 204 }),
        );
        const { user } = renderPage(<Register rows={rows} />);
        await user.click(await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" }));
        await user.click(screen.getByRole("button", { name: "Погодити вибрані" }));
        const heading = await screen.findByRole("heading", { name: "Погодити вибрані документи?" });
        const dialog = within(heading.closest("dialog") as HTMLElement);
        expect(dialog.getByText("Наказ c")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await user.type(dialog.getByLabelText(/Коментар/), "Без зауважень");
        await user.click(dialog.getByRole("button", { name: "Погодити" }));

        expect(await dialog.findByText("Погоджено: 2 з 3")).toBeInTheDocument();
        expect(dialog.getByText("Документ змінили й надіслали ще раз.")).toBeInTheDocument();
        expect(calls.map((call) => call.body)).toEqual([
            { submittedAt: "2026-11-01T08:00:00Z", comment: "Без зауважень" },
            { submittedAt: "2026-11-02T08:00:00Z", comment: "Без зауважень" },
            { submittedAt: "2026-11-02T08:00:00Z", comment: "Без зауважень" },
        ]);

        refused = false;
        await user.click(await dialog.findByRole("button", { name: "Погодити решту" }));
        expect(await dialog.findByText("Погоджено: 3 з 3")).toBeInTheDocument();
        expect(calls).toHaveLength(4);
        await waitFor(() => expect(dialog.queryByRole("button", { name: "Погодити решту" })).not.toBeInTheDocument());
    });

    it("stops after the document under way and leaves the others chosen", async () => {
        const rows = ["a", "b", "c"].map((id) => makeAwaitingRow(id, { awaitedRole: "Approve" }));
        let finish = () => {};
        const held = new Promise<Response>((resolve) => {
            finish = () => resolve(new Response(null, { status: 204 }));
        });
        const calls = mockApi("post", "/api/v1/documents/{id}/approval", () => held);
        const { user } = renderPage(<Register rows={rows} />);
        await user.click(await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" }));
        await user.click(screen.getByRole("button", { name: "Погодити вибрані" }));
        const heading = await screen.findByRole("heading", { name: "Погодити вибрані документи?" });
        const modal = heading.closest("dialog") as HTMLElement;
        const dialog = within(modal);
        expect(dialog.queryByRole("button", { name: "Зупинити" })).not.toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Погодити" }));
        await waitFor(() => expect(calls).toHaveLength(1));

        // Escape neither closes the window nor stops anything.
        fireEvent(modal, new Event("cancel", { cancelable: true }));
        expect(dialog.getByRole("button", { name: "Зупинити" })).toBeEnabled();

        await user.click(dialog.getByRole("button", { name: "Зупинити" }));
        expect(dialog.getByRole("button", { name: "Зупиняємо після цього документа…" })).toHaveAttribute("aria-disabled", "true");
        finish();

        const outcome = await dialog.findByText("Зупинено: погоджено 1 з 3. Залишилися 2 документи, їх не змінено.");
        expect(outcome).toHaveAttribute("role", "status");
        await waitFor(() => expect(outcome).toHaveFocus());
        expect(calls).toHaveLength(1);
        expect(dialog.getAllByText("Не розпочато")).toHaveLength(2);
        await user.click(dialog.getByRole("button", { name: "Готово" }));
        expect(box("a")).not.toBeChecked();
        expect(box("b")).toBeChecked();
        expect(box("c")).toBeChecked();
    });

    it("acknowledges the chosen documents without asking for words", async () => {
        const calls = mockApi("post", "/api/v1/documents/{id}/acknowledgement", 204);
        const { user } = renderPage(<Register rows={[makeAwaitingRow("a", { awaitedRole: "Acknowledge" })]} />);
        await user.click(await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" }));
        await user.click(screen.getByRole("button", { name: "Ознайомитися з вибраними" }));
        const heading = await screen.findByRole("heading", { name: "Підтвердити ознайомлення з вибраними документами?" });
        const dialog = within(heading.closest("dialog") as HTMLElement);
        expect(dialog.queryByLabelText(/Коментар/)).not.toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Підтвердити ознайомлення" }));

        expect(await dialog.findByText("Ознайомлено: 1 з 1")).toBeInTheDocument();
        expect(calls[0]?.body).toEqual({ submittedAt: "2026-11-02T08:00:00Z" });
    });

    it("confirms a round of acquaintance and a step of a route in one go, each its own way", async () => {
        const steps = mockApi("post", "/api/v1/documents/{id}/acknowledgement", 204);
        const rounds = mockApi("post", "/api/v1/documents/{id}/acquaintance", 204);
        const acquaintance = { roundId: "r1", dueAt: null, requiresSignature: false, fileSha256: "ab" };
        const rows = [
            makeAwaitingRow("a", { awaitedRole: "Acknowledge" }),
            makeAwaitingRow("b", { awaitedRole: null, canAct: false, status: "Signed", acquaintance }),
        ];
        const { user } = renderPage(<Register rows={rows} />);
        await user.click(await screen.findByRole("checkbox", { name: "Вибрати всі на сторінці" }));
        await user.click(screen.getByRole("button", { name: "Ознайомитися з вибраними" }));
        const heading = await screen.findByRole("heading", { name: "Підтвердити ознайомлення з вибраними документами?" });
        const dialog = within(heading.closest("dialog") as HTMLElement);
        await user.click(dialog.getByRole("button", { name: "Підтвердити ознайомлення" }));

        expect(await dialog.findByText("Ознайомлено: 2 з 2")).toBeInTheDocument();
        expect(steps).toHaveLength(1);
        expect(rounds.map((call) => call.body)).toEqual([{ roundId: "r1", fileSha256: "ab" }]);
    });
});
