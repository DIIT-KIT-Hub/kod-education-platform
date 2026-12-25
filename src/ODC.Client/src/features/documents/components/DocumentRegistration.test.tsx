import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { DocumentRegistration } from "./DocumentRegistration";

/**
 * What the journals say of a document: nothing yet.
 * @param changes What differs.
 * @returns The state.
 */
function makeState(changes: Partial<Schemas["DocumentRegistrationStateDto"]> = {}): Schemas["DocumentRegistrationStateDto"] {
    return { registration: null, awaits: false, canRegister: false, canChange: false, journals: [], suggestedJournalId: null, ...changes };
}

/**
 * Renders the block of document `doc-1`.
 * @param state What the server answers.
 * @returns The page.
 */
function renderBlock(state: Schemas["DocumentRegistrationStateDto"]) {
    mockApi("get", "/api/v1/documents/{id}/registration", state);
    return renderPage(<DocumentRegistration documentId="doc-1" />, { path: "/documents/:id", url: "/documents/doc-1" });
}

/** An outgoing document in its journal. */
const registration: Schemas["RegistrationDetailsDto"] = {
    index: "ВИХ-2026/000007",
    registeredOn: "2026-11-05",
    flow: "Outgoing",
    journalId: "j-out",
    journalName: "Вихідні документи",
    correspondentId: null,
    correspondentName: "ТОВ «Промінь»",
    correspondentNumber: null,
    correspondentDate: null,
    way: "Post",
    summary: "Про постачання",
    sheetCount: 2,
    annexCount: null,
    registrar: null,
};

describe("DocumentRegistration", () => {
    it("shows the index, the day and the addressee and saves changed facts", async () => {
        const saved = mockApi("put", "/api/v1/documents/{id}/registration", 204);
        const { user } = renderBlock(makeState({ registration, canChange: true }));

        expect(await screen.findByText("ВИХ-2026/000007")).toBeInTheDocument();
        expect(screen.getByText("05.11.2026")).toBeInTheDocument();
        expect(screen.getByText("ТОВ «Промінь»")).toBeInTheDocument();
        expect(screen.getByText("Автоматично, після завершення маршруту")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Вихідні документи" })).toHaveAttribute("href", "/documents/journals/j-out");

        await user.click(screen.getByRole("button", { name: "Змінити відомості" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Змінити відомості реєстрації?" }));
        await user.type(dialog.getByRole("textbox", { name: "Додатків" }), "3");
        await user.click(dialog.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.body).toMatchObject({ correspondentName: "ТОВ «Промінь»", way: "Post", sheetCount: 2, annexCount: 3 });
    });

    it("registers a document that waits for its number", async () => {
        const saved = mockApi("post", "/api/v1/documents/{id}/registration", 204);
        const { user } = renderBlock(
            makeState({
                awaits: true,
                canRegister: true,
                journals: [
                    { id: "j-out", name: "Вихідні документи", flow: "Outgoing" },
                    { id: "j-int", name: "Внутрішні документи", flow: "Internal" },
                ],
                suggestedJournalId: "j-out",
            }),
        );

        expect(await screen.findByText(/Номер з'явиться, коли документ зареєструють/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зареєструвати" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Зареєструвати документ?" }));
        expect(dialog.getByRole("textbox", { name: "Адресат" })).toBeInTheDocument();
        await chooseOption(user, "Журнал реєстрації", "Внутрішні документи");
        expect(dialog.queryByRole("textbox", { name: "Адресат" })).not.toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Зареєструвати" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.body).toMatchObject({ journalId: "j-int", facts: { correspondentName: null } });
    });

    it("shows nothing of a document no journal has to do with", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/registration", makeState());
        renderPage(<DocumentRegistration documentId="doc-1" />, { path: "/documents/:id", url: "/documents/doc-1" });

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByRole("heading", { name: "Реєстрація" })).not.toBeInTheDocument();
    });
});
