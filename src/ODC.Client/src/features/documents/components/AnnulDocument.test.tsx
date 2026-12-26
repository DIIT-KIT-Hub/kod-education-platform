import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { makeCompletedDocument } from "@/features/documents/testing/acquaintance";
import { makeFinishedRoute, makeParty } from "@/features/documents/testing/annulment";
import { AnnulDocument } from "./AnnulDocument";

/** A document two people signed, a third only acknowledged and a fourth sealed. */
const signed = makeCompletedDocument({
    stages: makeFinishedRoute(
        makeParty(),
        makeParty({ userId: "user-3", fullName: "Бондар Олег Іванович" }),
        makeParty({ userId: "user-4", fullName: "Мельник Ірина Павлівна", role: "Acknowledge", status: "Acknowledged" }),
        makeParty({ userId: "user-5", fullName: "Савченко Олена Петрівна", role: "Seal" }),
    ),
});

/**
 * Renders the button and opens its dialog.
 * @param document The document.
 * @returns The rendered page and the dialog.
 */
async function openDialog(document: Schemas["DocumentDetailsDto"] = signed) {
    const page = renderPage(<AnnulDocument document={document} disabled={false} />);
    await page.user.click(screen.getByRole("button", { name: "Анулювати за згодою сторін" }));
    return { ...page, dialog: within(await screen.findByRole("dialog", { name: "Анулювати документ за згодою сторін?" })) };
}

describe("AnnulDocument", () => {
    it("says what happens and names those who signed", async () => {
        const { dialog } = await openDialog();

        expect(dialog.getByText(/Документ залишиться чинним, доки акт не підпишуть усі\./)).toBeInTheDocument();
        expect(dialog.getByText("Акт мають підписати:")).toBeInTheDocument();
        expect(dialog.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
            expect.stringContaining("Коваленко Марія Андріївна"),
            expect.stringContaining("Бондар Олег Іванович"),
        ]);
        expect(dialog.queryByText(/всі його додатки/)).not.toBeInTheDocument();
    });

    it("asks those who approved a document nobody signed, and names the annexes", async () => {
        const { dialog } = await openDialog(
            makeCompletedDocument({
                status: "Approved",
                annexCount: 2,
                stages: makeFinishedRoute(makeParty({ role: "Approve", status: "Approved" })),
            }),
        );

        expect(dialog.getByText("Акт мають погодити:")).toBeInTheDocument();
        expect(dialog.getAllByRole("listitem")).toHaveLength(1);
        expect(dialog.getByText("Разом із документом буде анульовано всі його додатки.")).toBeInTheDocument();
    });

    it("sends nothing without a reason", async () => {
        const calls = mockApi("post", "/api/v1/documents/{id}/annulment", { id: "act-1" });
        const { user, dialog } = await openDialog();

        await user.click(dialog.getByRole("button", { name: "Надіслати акт сторонам" }));

        expect(await dialog.findByText("Вкажіть причину: її побачать сторони.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);
    });

    it("sends the reason once and opens the act", async () => {
        const calls = mockApi("post", "/api/v1/documents/{id}/annulment", { id: "act-1" });
        const { user, dialog } = await openDialog();

        await user.type(dialog.getByRole("textbox", { name: /Причина анулювання/ }), "  Роботи не виконуватимуть ");
        await user.click(dialog.getByRole("button", { name: "Надіслати акт сторонам" }));

        expect(await navigatedTo()).toBe("/documents/act-1");
        expect(screen.getByText("Акт про анулювання надіслано сторонам")).toBeInTheDocument();
        expect(calls.map((call) => call.path)).toEqual(["/api/v1/documents/doc-1/annulment"]);
        expect(calls[0]?.body).toEqual({ reason: "Роботи не виконуватимуть" });
    });

    it("closes when the parties are deciding already", async () => {
        mockApi("post", "/api/v1/documents/{id}/annulment", () =>
            problem(409, "annulment_in_progress", "Сторони вже розглядають акт про анулювання цього документа."),
        );
        const { user, dialog } = await openDialog();

        await user.type(dialog.getByRole("textbox", { name: /Причина анулювання/ }), "Помилка в сумі");
        await user.click(dialog.getByRole("button", { name: "Надіслати акт сторонам" }));

        expect(await screen.findByText("Сторони вже розглядають акт про анулювання цього документа.")).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("keeps the reason after any other failure", async () => {
        mockApi("post", "/api/v1/documents/{id}/annulment", () => problem(429, "too_many_requests", "Забагато запитів."));
        const { user, dialog } = await openDialog();

        await user.type(dialog.getByRole("textbox", { name: /Причина анулювання/ }), "Помилка в сумі");
        await user.click(dialog.getByRole("button", { name: "Надіслати акт сторонам" }));

        expect(await screen.findByText("Забагато запитів.")).toBeInTheDocument();
        expect(dialog.getByRole("textbox", { name: /Причина анулювання/ })).toHaveValue("Помилка в сумі");
    });
});
