import { act, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, onTestFinished, vi } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { makeUserRef, type Schemas } from "@/test/factories";
import { makeOrdered, orderedText } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { DocumentSheetPage } from "./DocumentSheetPage";

/** The public address of the code in these tests. */
const address = "https://odc.test/verify/ORG-0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ";

afterEach(() => {
    vi.restoreAllMocks();
});

/**
 * A participant of the route.
 * @param overrides Changed fields.
 * @returns The participant.
 */
function makeParticipant(overrides: Partial<Schemas["DocumentParticipantDto"]> = {}): Schemas["DocumentParticipantDto"] {
    return {
        userId: "user-2",
        fullName: "Коваленко Марія Андріївна",
        position: "Начальник відділу",
        role: "Sign",
        status: "Signed",
        decidedAt: "2026-11-03T10:00:00Z",
        comment: null,
        photoId: null,
        waitingSince: null,
        actedBy: null,
        addressId: null,
        addressName: null,
        external: null,
        ...overrides,
    };
}

/**
 * A signed document that was approved before.
 * @param overrides Changed fields.
 * @returns The document.
 */
function makeDocument(overrides: Partial<Schemas["DocumentDetailsDto"]> = {}): Schemas["DocumentDetailsDto"] {
    return {
        id: "doc-1",
        registrationNumber: "2026/0001",
        title: "Про затвердження графіка відпусток",
        description: null,
        type: { id: "type-order", name: "Наказ" },
        fields: [],
        tags: [],
        counterparties: [],
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK" },
        status: "Signed",
        archivedFrom: null,
        author: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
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
        createdAt: "2026-11-01T09:30:00Z",
        registeredOn: null,
        submittedAt: "2026-11-02T09:30:00Z",
        completedAt: "2026-11-03T10:00:00Z",
        skippedStages: [],
        revision: null,
        annulmentParties: [],
        annexRevisions: [],
        stages: [
            {
                number: 1,
                isCurrent: false,
                participants: [
                    makeParticipant({
                        userId: "user-3",
                        fullName: "Бондар Олег Іванович",
                        position: "Юрист",
                        role: "Approve",
                        status: "Approved",
                    }),
                ],
                daysLimit: null,
                dueAt: null,
                addressees: [],
                conditions: [],
            },
            {
                number: 2,
                isCurrent: false,
                participants: [makeParticipant()],
                daysLimit: null,
                dueAt: null,
                addressees: [],
                conditions: [],
            },
        ],
        signatures: [
            {
                id: "sig-1",
                userId: "user-2",
                userName: "Коваленко Марія Андріївна",
                format: "CAdES",
                packaging: "Detached",
                level: "XL-CSK",
                keyMedia: "File",
                certificate: {
                    subjectFullName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
                    subjectOrganization: null,
                    subjectTaxId: "1234567890",
                    issuerName: "КНЕДП ДПС",
                    serialNumber: "58E2D9E7F900DD6E",
                    validFrom: null,
                    validTo: null,
                },
                signedAt: "2026-11-03T10:00:00Z",
                check: "Server",
                fileName: "order.pdf.p7s",
                size: 4096,
                actedFor: null,
                isExternal: false,
                kind: "Signature",
                organizationCode: null,
                organizationName: null,
            },
        ],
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
            canSeal: false,
            canAnnul: false,
        },
        combinedSignatureId: "sig-1",
        annulledSignatures: [],
        refusals: [],
        isContract: false,
        annexCount: 0,
        mainDocument: null,
        actingFor: null,
        annulment: null,
        annuls: null,
        origin: "Created",
        ...overrides,
    } as Schemas["DocumentDetailsDto"];
}

/**
 * The public code of the document.
 * @param overrides Changed fields.
 * @returns The code.
 */
function makeCode(overrides: Partial<Schemas["DocumentVerificationCodeDto"]> = {}): Schemas["DocumentVerificationCodeDto"] {
    return {
        code: "0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ",
        address,
        createdAt: "2026-11-04T08:00:00Z",
        isUnreadable: false,
        canCreate: false,
        canRevoke: true,
        ...overrides,
    };
}

/** No code yet, and the person may create one. */
const noCode = makeCode({ code: null, address: null, createdAt: null, canCreate: true, canRevoke: false });

/**
 * Renders the sheet.
 * @returns The rendered page.
 */
function renderSheet() {
    return renderPage(<DocumentSheetPage />, { path: "/documents/:id/sheet", url: "/documents/doc-1/sheet" });
}

describe("DocumentSheetPage", () => {
    it("shows the document, its signatures, its approvals and the QR code, and prints the finished PDF", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode());
        const open = vi.spyOn(window, "open").mockReturnValue(null);
        onTestFinished(() => open.mockRestore());
        const { user } = renderSheet();

        const sheet = within(await screen.findByRole("article", { name: "Аркуш підписів" }));
        expect(sheet.getByText("Моя організація")).toBeInTheDocument();
        expect(sheet.getByText("2026/0001")).toBeInTheDocument();
        expect(sheet.getByText("order.pdf")).toBeInTheDocument();
        expect(sheet.getByText("ab".repeat(32))).toBeInTheDocument();
        expect(sheet.getByRole("heading", { name: "Коваленко Марія Андріївна" })).toBeInTheDocument();
        expect(sheet.getByText("Начальник відділу")).toBeInTheDocument();
        expect(sheet.getByText("КНЕДП ДПС")).toBeInTheDocument();
        expect(sheet.getByText("58E2D9E7F900DD6E")).toBeInTheDocument();
        expect(sheet.getByRole("heading", { name: "Бондар Олег Іванович" })).toBeInTheDocument();
        expect(sheet.getByText(/Цей папір — копія/)).toBeInTheDocument();
        expect(sheet.getByText(address)).toBeInTheDocument();
        expect(sheet.getByRole("img", { name: "QR-код сторінки перевірки документа" })).toHaveAttribute(
            "src",
            `/api/v1/documents/doc-1/verification-code/qr?v=${encodeURIComponent("2026-11-04T08:00:00Z")}`,
        );
        // The taxpayer number of the certificate is not for paper.
        expect(sheet.queryByText(/1234567890/)).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Друкувати" }));
        expect(open).toHaveBeenCalledWith("/api/v1/documents/doc-1/sheet.pdf?inline=true", "_blank", "noopener,noreferrer");
    });

    it("orders the sheet as the server's PDF, and says why it could not", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode());
        const calls = mockApi("post", "/api/v1/documents/{id}/sheet.pdf", makeOrdered);
        const { user } = renderSheet();

        await user.click(await screen.findByRole("button", { name: "Підготувати PDF" }));
        expect(await screen.findByText(orderedText)).toBeInTheDocument();
        expect(calls.map(({ path }) => path)).toEqual(["/api/v1/documents/doc-1/sheet.pdf"]);

        mockApi("post", "/api/v1/documents/{id}/sheet.pdf", () => problem(409, "job_limit", "У Вас уже готується кілька файлів."));
        await user.click(screen.getByRole("button", { name: "Підготувати PDF" }));
        expect(await screen.findByText("У Вас уже готується кілька файлів.")).toBeInTheDocument();
    });

    it("leaves a guest the printing alone: they have no page of files", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode());
        const { queryClient } = renderSheet();
        await screen.findByRole("button", { name: "Підготувати PDF" });

        act(() => {
            queryClient.setQueryData(authContextQuery.queryKey, (context) =>
                context?.organization ? { ...context, organization: { ...context.organization, access: "Guest" as const } } : context,
            );
        });

        await waitFor(() => expect(screen.queryByRole("button", { name: "Підготувати PDF" })).not.toBeInTheDocument());
        expect(screen.getByRole("button", { name: "Друкувати" })).toBeInTheDocument();
    });

    it("marks the sheet of an annulled document with the day and the act", async () => {
        mockApi(
            "get",
            "/api/v1/documents/{id}",
            makeDocument({
                status: "Annulled",
                annulment: {
                    annulledAt: "2026-11-20T10:00:00Z",
                    actId: "act-1",
                    actNumber: "2026/0009",
                    reason: "Роботи не виконуватимуть",
                    startedAt: "2026-11-19T10:00:00Z",
                    agreed: 1,
                    parties: 1,
                },
            }),
        );
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode());
        renderSheet();

        const sheet = within(await screen.findByRole("article", { name: "Аркуш підписів" }));
        expect(sheet.getByRole("heading", { name: "Документ анульовано" })).toBeInTheDocument();
        expect(sheet.getByText("За згодою сторін він не чинний з 20.11.2026, 12:00.")).toBeInTheDocument();
        expect(sheet.getByText("Акт про анулювання № 2026/0009")).toBeInTheDocument();
        // The reason is the parties' own: the paper goes to others.
        expect(sheet.queryByText(/Роботи не виконуватимуть/)).not.toBeInTheDocument();
    });

    it("creates the code and shows it on the sheet", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        let code = noCode;
        mockApi("get", "/api/v1/documents/{id}/verification-code", () => Response.json(code));
        const created = mockApi("post", "/api/v1/documents/{id}/verification-code", () => {
            code = makeCode();
            return Response.json(code);
        });
        const { user } = renderSheet();

        await user.click(await screen.findByRole("button", { name: "Створити код перевірки" }));

        expect(await screen.findByRole("img", { name: "QR-код сторінки перевірки документа" })).toBeInTheDocument();
        expect(created).toHaveLength(1);
        expect(screen.queryByRole("button", { name: "Створити код перевірки" })).not.toBeInTheDocument();
    });

    it("revokes the code only after a confirmation", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        let code = makeCode();
        mockApi("get", "/api/v1/documents/{id}/verification-code", () => Response.json(code));
        const revoked = mockApi("delete", "/api/v1/documents/{id}/verification-code", () => {
            code = noCode;
            return new Response(null, { status: 204 });
        });
        const { user } = renderSheet();

        await user.click(await screen.findByRole("button", { name: "Відкликати код" }));
        const dialog = within(await screen.findByRole("dialog"));
        expect(revoked).toHaveLength(0);
        await user.click(dialog.getByRole("button", { name: "Відкликати код" }));

        await waitFor(() => expect(revoked).toHaveLength(1));
        expect(await screen.findByRole("button", { name: "Створити код перевірки" })).toBeInTheDocument();
        expect(screen.queryByRole("img", { name: "QR-код сторінки перевірки документа" })).not.toBeInTheDocument();
    });

    it("offers a guest neither the creation nor the revocation of the code", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument());
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode({ canRevoke: false }));
        renderSheet();

        expect(await screen.findByRole("button", { name: "Скопіювати адресу" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Відкликати код" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Створити код перевірки" })).not.toBeInTheDocument();
    });

    it("says that a document cannot be found", async () => {
        mockApi("get", "/api/v1/documents/{id}", problem(404, "not_found"));
        mockApi("get", "/api/v1/documents/{id}/verification-code", problem(404, "not_found"));
        renderSheet();

        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Друкувати" })).not.toBeInTheDocument();
    });

    it("names the annexes with their files and the addresses they are verified at", async () => {
        mockApi("get", "/api/v1/documents/{id}", makeDocument({ annexCount: 1 }));
        mockApi("get", "/api/v1/documents/{id}/verification-code", makeCode());
        mockApi("get", "/api/v1/documents/{id}/verification", {
            registrationNumber: "2026/0001",
            title: "Договір",
            file: { fileName: "order.pdf", contentType: "application/pdf", size: 2048, sha256: "ab".repeat(32), isPdf: true },
            signatures: [],
            annulledSignatures: [],
            preparedAt: "2026-11-05T08:00:00Z",
            annexes: [
                {
                    id: "a",
                    registrationNumber: "2026/0001/1",
                    title: "Кошторис",
                    file: { fileName: "k.pdf", contentType: "application/pdf", size: 10, sha256: "cd".repeat(32), isPdf: true },
                    signatureCount: 1,
                    verificationAddress: "https://odc.test/verify/ORG-ANNEX",
                },
            ],
            mainDocumentNumber: null,
            importedSignatures: null,
        });
        renderSheet();

        expect(await screen.findByRole("heading", { name: "Кошторис" })).toBeInTheDocument();
        expect(screen.getByText("cd".repeat(32))).toBeInTheDocument();
        expect(screen.getByText("https://odc.test/verify/ORG-ANNEX")).toBeInTheDocument();
    });
});
