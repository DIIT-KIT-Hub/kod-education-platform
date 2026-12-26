import { screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { SigningRoute } from "./SigningRoute";

/** The end of 12 January in Kyiv. */
const dueAt = "2027-01-12T21:59:59Z";

/**
 * A signer the document waits for since 8 January.
 * @param overrides Changed fields.
 * @returns The participant.
 */
function makeParticipant(overrides: Partial<Schemas["DocumentParticipantDto"]> = {}): Schemas["DocumentParticipantDto"] {
    return {
        userId: "user-2",
        fullName: "Коваленко Марія",
        position: null,
        role: "Sign",
        status: "Pending",
        decidedAt: null,
        comment: null,
        photoId: null,
        waitingSince: "2027-01-08T09:00:00Z",
        actedBy: null,
        addressId: null,
        addressName: null,
        external: null,
        ...overrides,
    };
}

/**
 * A document waiting on its first stage, with a second one after it.
 * @param current What differs in the current stage.
 * @param canMoveDeadline Whether the user may change its deadline.
 * @returns The document.
 */
function makeDocument(current: Partial<Schemas["DocumentStageDto"]> = {}, canMoveDeadline = false): Schemas["DocumentDetailsDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2027/0001",
        title: "Наказ",
        description: null,
        type: { id: "type-order", name: "Наказ" },
        fields: [],
        tags: [],
        counterparties: [],
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        status: "InSigning",
        archivedFrom: null,
        author: makeUserRef(),
        unit: { id: "unit-1", name: "Відділ кадрів" },
        file: {
            fileName: "order.pdf",
            contentType: "application/pdf",
            size: 2048,
            sha256: "ab".repeat(32),
            isPdf: true,
            textStatus: "Indexed",
            isTextTruncated: false,
        },
        createdAt: "2027-01-08T08:00:00Z",
        registeredOn: null,
        submittedAt: "2027-01-08T09:00:00Z",
        completedAt: null,
        skippedStages: [],
        revision: null,
        annulmentParties: [],
        annexRevisions: [],
        stages: [
            {
                number: 1,
                isCurrent: true,
                participants: [makeParticipant()],
                daysLimit: 4,
                dueAt,
                addressees: [],
                conditions: [],
                ...current,
            },
            {
                number: 2,
                isCurrent: false,
                participants: [makeParticipant({ userId: "user-3", fullName: "Бондар Олег", waitingSince: null })],
                daysLimit: 5,
                dueAt: null,
                addressees: [],
                conditions: [],
            },
        ],
        signatures: [],
        actions: {
            canEdit: false,
            canSubmit: false,
            canWithdraw: false,
            canSign: false,
            canReject: false,
            canApprove: false,
            canAcknowledge: false,
            canArchive: false,
            canRestore: false,
            canDelete: false,
            canMoveDeadline,
            canSeal: false,
            canAnnul: false,
        },
        combinedSignatureId: null,
        annulledSignatures: [],
        refusals: [],
        isContract: false,
        annexCount: 0,
        mainDocument: null,
        actingFor: null,
        annulment: null,
        annuls: null,
        origin: "Created",
    };
}

beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"], now: new Date("2027-01-10T08:00:00Z") });
});

afterEach(() => {
    vi.useRealTimers();
});

describe("the deadlines of a route", () => {
    it("shows the day, what is left of it and how long the document waits", () => {
        renderPage(<SigningRoute document={makeDocument()} />);

        expect(screen.getByText("до 12.01.2027")).toBeInTheDocument();
        expect(screen.getByText("Залишилося 2 дні")).toBeInTheDocument();
        expect(screen.getByText(/Очікується підпис · чекає 2 дні/)).toBeInTheDocument();
        expect(screen.getByText("Строк: 5 днів від початку етапу")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Змінити строк" })).not.toBeInTheDocument();
    });

    it("says nothing of a stage without a deadline", () => {
        renderPage(<SigningRoute document={makeDocument({ daysLimit: null, dueAt: null })} />);

        expect(screen.queryByText(/^до /)).not.toBeInTheDocument();
        expect(screen.queryByText(/Залишилося/)).not.toBeInTheDocument();
    });

    it("moves the deadline with a reason", async () => {
        const calls = mockApi("put", "/api/v1/documents/{id}/deadline", 204);
        const { user } = renderPage(<SigningRoute document={makeDocument({}, true)} />);

        await user.click(screen.getByRole("button", { name: "Змінити строк" }));
        const dialog = within(screen.getByRole("dialog", { name: "Змінити строк етапу?" }));
        await user.click(dialog.getByRole("button", { name: "Зберегти строк" }));
        expect(await dialog.findByText("Оберіть новий строк.")).toBeInTheDocument();
        expect(dialog.getByText("Вкажіть причину: її побачать учасники.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);

        await user.type(dialog.getByRole("textbox", { name: /Новий строк/ }), "20.01.2027");
        await user.type(dialog.getByRole("textbox", { name: /Причина/ }), "Підписант у відпустці");
        await user.click(dialog.getByRole("button", { name: "Зберегти строк" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toEqual({
            day: "2027-01-20",
            reason: "Підписант у відпустці",
            submittedAt: "2027-01-08T09:00:00Z",
            stage: 1,
        });
        expect(await screen.findByText("Строк змінено")).toBeInTheDocument();
    });

    it("says that the document has moved on and closes", async () => {
        mockApi("put", "/api/v1/documents/{id}/deadline", () => problem(409, "document_changed", "Документ уже перейшов на інший етап."));
        const { user } = renderPage(<SigningRoute document={makeDocument({ daysLimit: null, dueAt: null }, true)} />);

        await user.click(screen.getByRole("button", { name: "Встановити строк" }));
        const dialog = within(screen.getByRole("dialog", { name: "Встановити строк етапу?" }));
        await user.type(dialog.getByRole("textbox", { name: /Новий строк/ }), "20.01.2027");
        await user.type(dialog.getByRole("textbox", { name: /Причина/ }), "Терміново");
        await user.click(dialog.getByRole("button", { name: "Зберегти строк" }));

        expect(await screen.findByText("Документ уже перейшов на інший етап.")).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });
});
