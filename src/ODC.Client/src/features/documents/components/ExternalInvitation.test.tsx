import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerQuestion } from "@/features/documents/testing/helpers";
import { ExternalInvitation } from "./ExternalInvitation";

/**
 * An invitation that waits for the person, as its author sees it.
 * @param invitation What differs in the invitation.
 * @returns The participant's part.
 */
function makeExternal(invitation: Partial<Schemas["ExternalInvitationDto"]> = {}): Schemas["ExternalParticipantDto"] {
    return {
        email: "anna@example.com",
        taxNumber: "1234567899",
        edrpou: null,
        isEuropean: false,
        europeanIdentifier: null,
        invitation: {
            id: "inv-1",
            state: "Pending",
            expiresAt: "2026-12-20T10:00:00Z",
            letterAt: "2026-12-06T10:00:00Z",
            canResend: true,
            canRevoke: true,
            ...invitation,
        },
    };
}

/**
 * Renders the block of an invited person.
 * @param external The participant's part.
 * @returns The page.
 */
function renderInvitation(external: Schemas["ExternalParticipantDto"]) {
    return renderPage(<ExternalInvitation documentId="doc-1" name="Мельник Анна" external={external} />);
}

describe("ExternalInvitation", () => {
    it("shows the author the address, the state and the end", async () => {
        renderInvitation(makeExternal());

        expect(await screen.findByText("anna@example.com · РНОКПП 1234567899")).toBeInTheDocument();
        expect(screen.getByText("Запрошено")).toBeInTheDocument();
        expect(screen.getByText(/діє до 20\.12\.2026/)).toBeInTheDocument();
    });

    it("says that a person with a certificate issued in the EU signs in a program of their own", async () => {
        renderInvitation({ ...makeExternal(), taxNumber: null, isEuropean: true, europeanIdentifier: "PNOEE-38001085718" });

        expect(await screen.findByText("Без облікового запису · підписує у власній програмі ключем, виданим у ЄС")).toBeInTheDocument();
        expect(screen.getByText("anna@example.com · ідентифікатор із сертифіката PNOEE-38001085718")).toBeInTheDocument();
        expect(screen.queryByText("Без облікового запису · підписує за запрошенням")).not.toBeInTheDocument();
    });

    it("shows other readers the state alone", async () => {
        renderInvitation({ ...makeExternal({ canResend: false, canRevoke: false }), email: null, taxNumber: null });

        expect(await screen.findByText("Запрошено")).toBeInTheDocument();
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
        expect(screen.queryByText("example.com", { exact: false })).not.toBeInTheDocument();
    });

    it("sends a new code after a question", async () => {
        const calls = mockApi("post", "/api/v1/documents/{id}/external-invitations/{invitationId}/letters");
        const { user } = renderInvitation(makeExternal());
        await user.click(await screen.findByRole("button", { name: "Надіслати ще раз" }));
        await answerQuestion(user, "Надіслати ще раз");

        expect(await screen.findByText("Запрошення надіслано")).toBeInTheDocument();
        expect(calls.map((call) => call.path)).toEqual(["/api/v1/documents/doc-1/external-invitations/inv-1/letters"]);
    });

    it("ends the invitation after a question and tells a refusal", async () => {
        const calls = mockApi(
            "delete",
            "/api/v1/documents/{id}/external-invitations/{invitationId}",
            problem(409, "conflict", "Документ більше не очікує рішення цієї особи. Оновіть сторінку."),
        );
        const { user } = renderInvitation(makeExternal());
        await user.click(await screen.findByRole("button", { name: "Відкликати запрошення" }));
        await answerQuestion(user, "Відкликати запрошення");

        expect(await screen.findByText("Документ більше не очікує рішення цієї особи. Оновіть сторінку.")).toBeInTheDocument();
        expect(calls).toHaveLength(1);
    });
});
