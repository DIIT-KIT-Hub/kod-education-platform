import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { SigningWizardProps } from "@/shared/signing/SigningWizard";
import { Permissions } from "@/shared/session/session";
import { sha256 } from "@/shared/signing/formats";
import { makeUser, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { resetSigning } from "@/test/signing";
import { makeAsked } from "@/features/documents/testing/acquaintance";
import { makeAnnex, makeCondition } from "@/features/documents/testing/helpers";
import { DocumentPage } from "./DocumentPage";

/** The props the signing wizard stand-in received, newest last. */
const wizardProps: SigningWizardProps[] = [];

/** How many times the signing wizard stand-in was mounted. */
const wizardMounts = { count: 0 };

// The wizard has its own tests (shared/signing/SigningWizard.test.tsx, over a fake worker client); here it is a
// stand-in that shows what the page passes to it.
vi.mock("@/shared/signing/SigningWizard", async () => {
    const { useEffect } = await import("react");
    return {
        /**
         * Stands in for the signing wizard.
         * @param props The props of the real wizard.
         * @returns Buttons that report a busy state and a finished signature.
         */
        SigningWizard(props: SigningWizardProps) {
            wizardProps.push(props);
            useEffect(() => {
                wizardMounts.count++;
            }, []);
            return (
                <div data-testid="wizard" data-active={String(props.active)}>
                    <button type="button" onClick={() => props.onBusyChange?.(true)}>
                        wizard busy
                    </button>
                    <button type="button" onClick={() => props.onBusyChange?.(false)}>
                        wizard idle
                    </button>
                    <button type="button" onClick={() => props.onSigned?.()}>
                        wizard signed
                    </button>
                </div>
            );
        },
    };
});

/** The bytes the viewer was given, newest last (pdf.js cannot draw in a test: shared/pdf has its own). */
const viewed: ArrayBuffer[] = [];

// The window that signs a document with its annexes starts the worker of the IIT library, which a test cannot run: the
// client is a fake that answers like it (@/test/signing).
vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

vi.mock("@/shared/pdf/pdfDocument", async (original) => ({
    ...(await original<typeof import("@/shared/pdf/pdfDocument")>()),
    openPdf: (bytes: ArrayBuffer) => {
        viewed.push(bytes);
        return new Promise(() => undefined);
    },
}));

// The sections under the card read data of their own and have their own tests.
vi.mock("@/features/documents/components/DocumentCase", () => ({ DocumentCase: () => null }));
vi.mock("@/features/documents/components/DocumentChecks", () => ({ DocumentChecks: () => null }));
vi.mock("@/features/documents/components/DocumentComments", () => ({ DocumentComments: () => null }));
vi.mock("@/features/documents/components/DocumentHistory", () => ({ DocumentHistory: () => null }));
vi.mock("@/features/documents/components/DocumentLinks", () => ({ DocumentLinks: () => null }));
vi.mock("@/features/documents/components/DocumentResolutions", () => ({ DocumentResolutions: () => null }));
vi.mock("@/features/documents/components/DocumentRegistration", () => ({ DocumentRegistration: () => null }));
vi.mock("@/features/documents/components/LongTermCopies", () => ({ LongTermCopies: () => null }));
vi.mock("@/features/documents/components/DocumentViews", () => ({ DocumentViews: () => null }));

beforeEach(() => {
    mockApi("post", "/api/v1/documents/{id}/views", 204);
    mockApi("get", "/api/v1/documents/{id}/acquaintance", { canStart: false, canKeep: false, mine: [], rounds: [] });
});

afterEach(() => {
    viewed.length = 0;
    wizardProps.length = 0;
    wizardMounts.count = 0;
    resetSigning();
});

/** No action allowed. */
const noActions: Schemas["DocumentActionsDto"] = {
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
    canMoveDeadline: false,
    canSeal: false,
    canAnnul: false,
};

/**
 * A signature of the document.
 * @param overrides Changed fields.
 * @returns The signature.
 */
function makeSignature(overrides: Partial<Schemas["DocumentSignatureItemDto"]> = {}): Schemas["DocumentSignatureItemDto"] {
    return {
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
        ...overrides,
    };
}

/**
 * What the rows of a grid of signatures show.
 * @param caption The caption of the grid.
 * @returns The texts of the cells of every row.
 */
function signatureRows(caption: string): (string | null)[][] {
    return within(screen.getByRole("table", { name: caption }))
        .getAllByRole("row")
        .slice(1)
        .map((row) =>
            within(row)
                .getAllByRole("cell")
                .map((cell) => cell.textContent),
        );
}

/**
 * A participant of the route, a signer by default.
 * @param overrides Changed fields.
 * @returns The participant.
 */
function makeSigner(overrides: Partial<Schemas["DocumentParticipantDto"]> = {}): Schemas["DocumentParticipantDto"] {
    return {
        userId: "user-2",
        fullName: "Коваленко Марія Андріївна",
        position: "Начальник відділу",
        role: "Sign",
        status: "Pending",
        decidedAt: null,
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
 * The stages of a route.
 * @param current The number of the stage the document is on (0 for none).
 * @param stages The people of every stage.
 * @returns The stages.
 */
function makeStages(current: number, ...stages: Schemas["DocumentParticipantDto"][][]): Schemas["DocumentStageDto"][] {
    return stages.map((participants, index) => ({
        number: index + 1,
        isCurrent: index + 1 === current,
        participants,
        daysLimit: null,
        dueAt: null,
        addressees: [],
        conditions: [],
    }));
}

/**
 * The people the route of the card shows, each by their own row.
 * @param text A part of every name.
 * @returns The rows.
 */
function routeRows(text: string): HTMLElement[] {
    return screen.getAllByRole("listitem").filter((item) => item.textContent?.includes(text) && !item.querySelector("li"));
}

/**
 * A document as the card shows it.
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
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        status: "Draft",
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
        submittedAt: null,
        completedAt: null,
        stages: [],
        skippedStages: [],
        revision: null,
        annulmentParties: [],
        annexRevisions: [],
        signatures: [],
        actions: noActions,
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
        ...overrides,
    };
}

/**
 * Mocks the document card.
 * @param document The document (or a function answering every load).
 * @returns The recorded calls.
 */
function mockDocument(document: Schemas["DocumentDetailsDto"]) {
    return mockApi("get", "/api/v1/documents/{id}", document);
}

/**
 * Renders the card of document `doc-1`.
 * @param user The signed-in user (with every permission by default).
 * @returns The rendered page.
 */
function renderDocument(user?: Schemas["CurrentUserResponseDto"]) {
    return renderPage(<DocumentPage />, { path: "/documents/:id", url: "/documents/doc-1", user });
}

/**
 * Waits for the card to load.
 * @returns The heading.
 */
async function loaded() {
    return screen.findByRole("heading", { level: 1, name: "Про затвердження графіка відпусток" });
}

/**
 * The open confirmation or form dialog with the given title.
 * @param title The title.
 * @returns Queries inside the dialog.
 */
async function dialog(title: string) {
    const heading = await screen.findByRole("heading", { name: title });
    return within(heading.closest("dialog") as HTMLElement);
}

/**
 * The open signing window with its wizard, whose code is loaded only when the window opens.
 * @returns Queries inside the window.
 */
async function signingWindow() {
    const signing = await dialog("Підписання документа");
    await signing.findByTestId("wizard");
    return signing;
}

describe("DocumentPage", () => {
    it("tells the server once that the card was opened", async () => {
        mockDocument(makeDocument());
        const views = mockApi("post", "/api/v1/documents/{id}/views", 204);
        renderDocument();
        await loaded();

        await waitFor(() => expect(views).toHaveLength(1));
        expect(views[0]?.path).toMatch(/\/documents\/doc-1\/views$/);
    });

    it("does not count the author's own opening", async () => {
        const reader = makeUser();
        mockDocument(makeDocument({ author: makeUserRef({ id: reader.id }) }));
        const views = mockApi("post", "/api/v1/documents/{id}/views", 204);
        renderDocument(reader);
        await loaded();

        expect(views).toHaveLength(0);
    });

    it("shows a PDF in a window over the card after comparing its checksum with the registered one", async () => {
        const content = "%PDF-1.7 наказ";
        const digest = await sha256(new TextEncoder().encode(content).buffer);
        const base = makeDocument();
        mockDocument({ ...base, file: { ...base.file, sha256: digest } });
        const downloads = mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", content));
        const { user } = renderDocument();
        await loaded();
        expect(downloads).toHaveLength(0);

        await user.click(screen.getByRole("button", { name: "Переглянути" }));

        const viewer = await dialog("order.pdf");
        await waitFor(() => expect(viewed.map((bytes) => new TextDecoder().decode(bytes))).toEqual([content]));
        await user.click(viewer.getByRole("button", { name: "Закрити" }));
        await waitFor(() => expect(screen.queryByRole("heading", { name: "order.pdf" })).not.toBeInTheDocument());
    });

    it("offers the acquaintance once the file was downloaded", async () => {
        mockDocument(makeDocument({ status: "Signed" }));
        mockApi("get", "/api/v1/documents/{id}/acquaintance", { canStart: false, canKeep: false, mine: [makeAsked()], rounds: [] });
        const { user } = renderDocument(makeUser({ id: "reader-of-a-round" }));
        await loaded();
        const confirm = await screen.findByRole("button", { name: "Ознайомитися" });
        expect(confirm).toBeDisabled();

        const [download] = screen.getAllByRole("link", { name: "Завантажити" });
        // The browser of the tests would follow the link.
        download?.addEventListener("click", (event) => event.preventDefault());
        await user.click(download as HTMLElement);

        await waitFor(() => expect(confirm).toBeEnabled());
    });

    it("does not show a file with another checksum", async () => {
        mockDocument(makeDocument());
        mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7 інший"));
        const { user } = renderDocument();
        await loaded();

        await user.click(screen.getByRole("button", { name: "Переглянути" }));

        expect(
            await screen.findByText(/Контрольна сума файлу не збігається із зареєстрованою, тому показати його не можна/),
        ).toBeInTheDocument();
        expect(viewed).toEqual([]);
    });

    it("shows a text file from the bytes whose checksum it compared", async () => {
        const content = "Текст наказу";
        const base = makeDocument();
        mockDocument({
            ...base,
            file: { ...base.file, fileName: "order.txt", isPdf: false, sha256: await sha256(new TextEncoder().encode(content).buffer) },
        });
        mockApi("get", "/api/v1/documents/{id}/file", () => file("order.txt", content));
        const { user } = renderDocument();
        await loaded();

        await user.click(screen.getByRole("button", { name: "Переглянути" }));

        const viewer = await dialog("order.txt");
        expect(await viewer.findByText(content)).toBeInTheDocument();
    });

    it("tells whether the text of the file can be searched", async () => {
        const base = makeDocument();
        mockDocument({ ...base, file: { ...base.file, textStatus: "NoText" } });
        renderDocument();
        await loaded();

        expect(screen.getByText("Технічні відомості").closest("details")).toContainElement(screen.getByText("Немає текстового шару"));
    });

    it("offers only the download of a file of another format", async () => {
        const base = makeDocument();
        mockDocument({ ...base, file: { ...base.file, fileName: "order.docx", isPdf: false } });
        renderDocument();
        await loaded();

        expect(screen.queryByRole("button", { name: "Переглянути" })).not.toBeInTheDocument();
        expect(screen.getByText("Перегляд цього формату недоступний — завантажте файл")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити" })).toHaveAttribute("href", "/api/v1/documents/doc-1/file");
    });

    it("shows a skeleton while the document loads", async () => {
        mockApi("get", "/api/v1/documents/{id}", () => new Promise(() => undefined));
        renderDocument();

        expect(await screen.findByRole("status", { name: "Завантаження" })).toBeInTheDocument();
    });

    it("says the document was not found and links back to the registry", async () => {
        mockApi("get", "/api/v1/documents/{id}", () => problem(404, "not_found", "Документ не знайдено або видалено."));
        const { user } = renderDocument();

        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Документ не існує, або у Вас немає до нього доступу.")).toBeInTheDocument();
        // The answer is the page's own state, not a failure: no toast.
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "До документів" }));
        expect(await navigatedTo()).toBe("/documents");
    });

    it("keeps the card when a later reading fails, and leaves it only once the document is gone", async () => {
        mockDocument(makeDocument());
        const { queryClient } = renderDocument();
        await loaded();

        // The server is in trouble: the reason is a toast, the card stays as it was read.
        mockApi("get", "/api/v1/documents/{id}", () => problem(500, "error", "Помилка сервера."));
        await queryClient.invalidateQueries({ queryKey: ["documents"] });
        expect(await screen.findByText("Помилка сервера.")).toBeInTheDocument();
        expect(screen.getByRole("heading", { level: 1, name: "Про затвердження графіка відпусток" })).toBeInTheDocument();

        mockApi("get", "/api/v1/documents/{id}", () => problem(404, "not_found", "Документ не знайдено або видалено."));
        await queryClient.invalidateQueries({ queryKey: ["documents"] });
        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { level: 1, name: "Про затвердження графіка відпусток" })).not.toBeInTheDocument();
    });

    it("loads the document by the id of the address", async () => {
        const calls = mockDocument(makeDocument());
        renderDocument();

        await loaded();
        expect(calls[0]?.path).toBe("/api/v1/documents/doc-1");
    });

    it("shows the header with the number, the state and the type", async () => {
        mockDocument(makeDocument({ status: "Signed", type: { id: "type-contract", name: "Договір" } }));
        renderDocument();

        await loaded();
        const breadcrumbs = within(screen.getByRole("navigation", { name: "Навігаційний ланцюжок" }));
        expect(breadcrumbs.getByRole("link", { name: "Документи" })).toHaveAttribute("href", "/documents");
        expect(breadcrumbs.getByText("№ 2026/0001")).toHaveAttribute("aria-current", "page");
        // The page header holds the breadcrumbs; other banners (dialog headers) are not part of it.
        const header = within(screen.getByRole("navigation", { name: "Навігаційний ланцюжок" }).closest("header") ?? document.body);
        expect(header.getByText("Підписано")).toBeInTheDocument();
        expect(header.getByText("Договір")).toBeInTheDocument();
        // The number stands in the breadcrumbs and in the details, not in a badge as well.
        expect(header.getAllByText("№ 2026/0001")).toHaveLength(1);
    });

    it("shows the file with its size, type, SHA-256 and a download link", async () => {
        mockDocument(makeDocument());
        renderDocument();

        await loaded();
        expect(screen.getByText("order.pdf")).toBeInTheDocument();
        expect(screen.getByText("2 КБ · PDF")).toBeInTheDocument();
        expect(screen.getByText("Технічні відомості").closest("details")).toContainElement(screen.getByText("ab".repeat(32)));
        const download = screen.getByRole("link", { name: "Завантажити" });
        expect(download).toHaveAttribute("href", "/api/v1/documents/doc-1/file");
        expect(download).toHaveAttribute("download", "");
    });

    it("shows the own fields of the type as people read them, and the tags", async () => {
        mockDocument(
            makeDocument({
                fields: [
                    { key: "partner", label: "Контрагент", kind: "Text", value: "ТОВ «Приклад»" },
                    { key: "sum", label: "Сума", kind: "Number", value: "1250.50" },
                    { key: "until", label: "Діє до", kind: "Date", value: "2027-03-09" },
                    { key: "paid", label: "Сплачено", kind: "Flag", value: "false" },
                ],
                tags: ["закупівлі"],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Контрагент").nextElementSibling).toHaveTextContent("ТОВ «Приклад»");
        expect(screen.getByText("Сума").nextElementSibling).toHaveTextContent("1250,50");
        expect(screen.getByText("Діє до").nextElementSibling).toHaveTextContent("09.03.2027");
        expect(screen.getByText("Сплачено").nextElementSibling).toHaveTextContent("Ні");
        expect(screen.getByRole("link", { name: /закупівлі/ })).toBeInTheDocument();
    });

    it("lists the details of the document", async () => {
        mockDocument(
            makeDocument({
                submittedAt: "2026-11-02T08:00:00Z",
                description: "Графік на 2027 рік.",
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Реєстраційний номер").nextElementSibling).toHaveTextContent("2026/0001");
        // The type is in the header and the order of signing in the route: neither is repeated.
        expect(screen.queryByText("Вид")).not.toBeInTheDocument();
        expect(screen.queryByText("Порядок підписання")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відділ кадрів" })).toHaveAttribute("href", "/structure/unit-1");
        expect(screen.getByText("Автор").nextElementSibling).toHaveTextContent("Шевченко Тарас Григорович");
        expect(screen.getByText("Створено").nextElementSibling).toHaveTextContent("01.11.2026, 11:30");
        expect(screen.getByText("Надіслано").nextElementSibling).toHaveTextContent("02.11.2026, 10:00");
        // What has not happened has no row.
        expect(screen.queryByText("Завершено")).not.toBeInTheDocument();
        expect(screen.getByText("Графік на 2027 рік.")).toBeInTheDocument();
    });

    it("does not lead where the person may not go", async () => {
        mockDocument(makeDocument({ signatures: [makeSignature()] }));
        renderDocument(makeUser({ permissions: [Permissions.documentsView] }));

        await loaded();
        expect(screen.getByText("Підрозділ").nextElementSibling).toHaveTextContent("Відділ кадрів");
        expect(screen.queryByRole("link", { name: "Відділ кадрів" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "«Перевірка підпису»" })).not.toBeInTheDocument();
    });

    it("says there is nobody on the route yet and shows no empty card of signatures", async () => {
        mockDocument(makeDocument());
        renderDocument();

        await loaded();
        expect(screen.queryByRole("heading", { name: "Підписи" })).not.toBeInTheDocument();
        expect(screen.queryByText("Надіслано")).not.toBeInTheDocument();
        expect(screen.getByText("Учасників не додано")).toBeInTheDocument();
        expect(screen.queryByText(/Це оригінал без підписів/)).not.toBeInTheDocument();
        expect(screen.queryByText("Документ з усіма підписами")).not.toBeInTheDocument();
    });

    it("lists the signatures with their certificates and signature files", async () => {
        mockDocument(
            makeDocument({
                status: "InSigning",
                signatures: [
                    makeSignature(),
                    makeSignature({
                        id: "sig-2",
                        format: "PAdES",
                        packaging: "Enveloped",
                        level: null,
                        certificate: { ...makeSignature().certificate, subjectFullName: "ІВАНЕНКО ПЕТРО", subjectTaxId: null },
                        check: "Library",
                    }),
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(signatureRows("Підписи")).toEqual([
            [
                "КОВАЛЕНКО МАРІЯ АНДРІЇВНА1234567890",
                "1",
                "03.11.2026, 12:00Перевірено",
                "CAdES-X Long (повні дані надавача)окремо від даних (зовнішній)",
                "КНЕДП ДПС58E2D9E7F900DD6E",
                "Файл підпису",
            ],
            [
                "ІВАНЕНКО ПЕТРО",
                "2",
                "03.11.2026, 12:00Не перевіреноНе перевірено сервером: прийнято без криптографічної перевірки",
                "PAdESз даними (внутрішній)",
                "КНЕДП ДПС58E2D9E7F900DD6E",
                "Підписаний PDF",
            ],
        ]);
        // One the server did not check: the card does not say that it checked them all.
        expect(screen.queryByText(/Сервер перевірив кожен підпис/)).not.toBeInTheDocument();
        // Two signatures need neither pages nor a search.
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Файл підпису" })).toHaveAttribute("href", "/api/v1/documents/doc-1/signatures/sig-1/file");
        expect(screen.getByRole("link", { name: "Підписаний PDF" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/signatures/sig-2/file",
        );
        expect(screen.getByText("Це оригінал без підписів. Підписані файли завантажуйте в розділі «Підписи».")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "«Перевірка підпису»" })).toHaveAttribute("href", "/signing/verify");
    });

    it("names the route's signature and every signature by its level, an unknown level as it is", async () => {
        mockDocument(
            makeDocument({
                signature: { format: "AsicE", packaging: "Enveloped", level: "B-LT", international: false },
                status: "InSigning",
                signatures: [makeSignature({ format: "CAdES", level: "B-LT" })],
                annulledSignatures: [
                    {
                        id: "ann-1",
                        userId: "user-2",
                        userName: "Коваленко Марія Андріївна",
                        format: "CAdES",
                        level: "T",
                        certificate: makeSignature().certificate,
                        signedAt: "2026-11-03T10:00:00Z",
                        check: "Server",
                        signedFileName: "order-v1.pdf",
                        reason: "FileReplaced",
                        annulledAt: "2026-11-04T10:00:00Z",
                        isExternal: false,
                        actedFor: null,
                        kind: "Signature",
                        organizationCode: null,
                        organizationName: null,
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("ASiC-E XAdES-B-LT")).toBeInTheDocument();
        // A level stored by an earlier version follows the format's name as it is.
        expect(signatureRows("Підписи")[0]?.[3]).toBe("CAdES B-LTокремо від даних (зовнішній)");
        expect(signatureRows("Анульовані підписи")[0]?.[2]).toBe("CAdES-Torder-v1.pdf");
    });

    it("keeps the annulled signatures with the version they signed", async () => {
        mockDocument(
            makeDocument({
                annulledSignatures: [
                    {
                        id: "ann-1",
                        userId: "user-2",
                        userName: "Коваленко Марія Андріївна",
                        format: "CAdES",
                        level: "XL-CSK",
                        certificate: makeSignature().certificate,
                        signedAt: "2026-11-03T10:00:00Z",
                        check: "Server",
                        signedFileName: "order-v1.pdf",
                        reason: "FileReplaced",
                        annulledAt: "2026-11-04T10:00:00Z",
                        isExternal: false,
                        actedFor: null,
                        kind: "Signature",
                        organizationCode: null,
                        organizationName: null,
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByRole("heading", { name: "Анульовані підписи" })).toBeInTheDocument();
        expect(signatureRows("Анульовані підписи")[0]?.[3]).toBe("04.11.2026, 12:00файл документа замінено");
        expect(screen.getByRole("link", { name: "Підписана версія" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/annulled-signatures/ann-1/document",
        );
    });

    it("asks the keeper for the seal of the organization, not for a signature", async () => {
        mockDocument(makeDocument({ status: "InSigning", actions: { ...noActions, canSeal: true, canReject: true } }));
        renderDocument();

        await loaded();
        expect(screen.getByText("Документ очікує на печатку організації")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Накласти печатку" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Підписати" })).not.toBeInTheDocument();
    });

    it("shows a seal as the organization's and who put it", async () => {
        mockDocument(
            makeDocument({
                signatures: [
                    makeSignature({ kind: "Seal", organizationCode: "00032112", organizationName: "Ліцей № 1", userName: "Бондар Олег" }),
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Печатка організації «Ліцей № 1»")).toBeInTheDocument();
        expect(screen.getByText("ЄДРПОУ 00032112")).toBeInTheDocument();
        expect(screen.getByText("Наклав(ла) Бондар Олег")).toBeInTheDocument();
    });

    it("tells a substitute whose place they take", async () => {
        mockDocument(
            makeDocument({
                status: "InSigning",
                actions: { ...noActions, canSign: true },
                actingFor: { person: makeUserRef({ id: "user-9", fullName: "Бондар Олег Петрович" }), role: "Sign" },
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Ви заміщуєте: Бондар Олег Петрович")).toBeInTheDocument();
    });

    it("shows a step of a group before anybody is found for it and who acted on it", async () => {
        const group = { id: "step-1", kind: "Group", name: "Бухгалтерія", role: "Approve", isUnfilled: false } as const;
        const [done, waiting] = makeStages(
            2,
            [
                makeSigner({ role: "Approve", status: "Approved", addressId: "step-1", addressName: "Бухгалтерія" }),
                makeSigner({
                    userId: "user-3",
                    fullName: "Бондар Олег Петрович",
                    role: "Approve",
                    status: "Superseded",
                    actedBy: "Коваленко Марія Андріївна",
                    addressId: "step-1",
                    addressName: "Бухгалтерія",
                }),
            ],
            [],
        );
        mockDocument(
            makeDocument({
                status: "InSigning",
                stages: [
                    { ...(done as Schemas["DocumentStageDto"]), addressees: [group] },
                    {
                        ...(waiting as Schemas["DocumentStageDto"]),
                        addressees: [{ ...group, id: "step-2", kind: "Position", name: "Директор, Фонд", isUnfilled: true }],
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Група «Бухгалтерія»: будь-хто")).toBeInTheDocument();
        expect(screen.getByText(/Виконано іншим учасником: Коваленко Марія Андріївна/)).toBeInTheDocument();
        expect(screen.getByText("Посада «Директор, Фонд»: будь-хто")).toBeInTheDocument();
        expect(screen.getByText(/Посаду зараз ніхто не обіймає/)).toBeInTheDocument();
        // Two steps, not three people.
        expect(screen.getByText(/виконано 1 з 2/)).toBeInTheDocument();
    });

    it("shows the stages the document was sent without and the rule of a conditional one", async () => {
        const [first] = makeStages(1, [makeSigner()]);
        mockDocument(
            makeDocument({
                status: "InSigning",
                stages: [{ ...(first as Schemas["DocumentStageDto"]), conditions: [makeCondition({ values: ["50000"] })] }],
                skippedStages: [
                    {
                        number: 2,
                        places: [{ name: "Шевчук Петро", role: "Approve" }],
                        reasons: [{ condition: makeCondition(), seen: "80000" }],
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Етап з умовою: Сума > 50 000")).toBeInTheDocument();
        const skipped = screen.getByRole("region", { name: "Пропущені етапи" });
        expect(skipped).toHaveTextContent("Шевчук Петро (Погоджує)");
        expect(skipped).toHaveTextContent("Сума 80 000 ≤ 100 000");
    });

    it("names the rules of the conditional stages before the document is sent", async () => {
        const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
        const [first] = makeStages(0, [makeSigner()]);
        mockDocument(
            makeDocument({
                stages: [{ ...(first as Schemas["DocumentStageDto"]), conditions: [makeCondition()] }],
                revision: 2,
                actions: { ...noActions, canSubmit: true },
            }),
        );
        const { user } = renderDocument();

        await loaded();
        await user.click(screen.getByRole("button", { name: "Надіслати на підпис" }));
        const question = await dialog("Надіслати документ?");
        expect(question.getByText(/відповідають умовам: Сума > 100 000\./)).toBeInTheDocument();
        expect(sent).toHaveLength(0);
        await user.click(question.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(sent[0]?.body).toEqual({ status: "InSigning", revision: 2, annexRevisions: [] }));
    });

    it("keeps the refusals of people the author took off the route", async () => {
        mockDocument(
            makeDocument({
                status: "Signed",
                refusals: [
                    {
                        id: "ref-1",
                        userId: "user-9",
                        fullName: "Бондар Олег Петрович",
                        reason: "Невірні дати",
                        refusedAt: "2026-11-04T10:00:00Z",
                        actedFor: null,
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByRole("heading", { name: "Попередні відмови" })).toBeInTheDocument();
        expect(signatureRows("Попередні відмови")[0]).toEqual(["Бондар Олег Петрович", "04.11.2026, 12:00", "Невірні дати"]);
    });

    it("offers the document with all signatures of a cumulative chain", async () => {
        mockDocument(
            makeDocument({
                status: "Signed",
                combinedSignatureId: "sig-2",
                signatures: [makeSignature(), makeSignature({ id: "sig-2" })],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Документ з усіма підписами")).toBeInTheDocument();
        const downloads = screen.getAllByRole("link", { name: "Завантажити" });
        expect(downloads.map((link) => link.getAttribute("href"))).toEqual([
            "/api/v1/documents/doc-1/file",
            "/api/v1/documents/doc-1/signatures/sig-2/file",
        ]);
        expect(screen.getAllByRole("link", { name: "Версія після цього підпису" })).toHaveLength(2);
        expect(screen.queryByText(/Це оригінал без підписів/)).not.toBeInTheDocument();
        expect(screen.getByText("Сервер перевірив кожен підпис, документ і кваліфікований сертифікат.")).toBeInTheDocument();
    });

    it("sorts the signatures by a column over all their pages, each with the place it has in the document", async () => {
        mockDocument(
            makeDocument({
                status: "Signed",
                combinedSignatureId: "sig-12",
                signatures: Array.from({ length: 12 }, (_, index) =>
                    makeSignature({
                        id: `sig-${index + 1}`,
                        userId: `user-${index + 1}`,
                        certificate: { ...makeSignature().certificate, subjectFullName: `ПІДПИСАНТ ${"ЛКЙІЗЖЕДГВБА"[index] ?? ""}` },
                    }),
                ),
            }),
        );
        const { user } = renderDocument();

        await loaded();
        const numbers = () => signatureRows("Підписи").map((cells) => cells[1]);
        const heading = (name: string) => within(screen.getByRole("table", { name: "Підписи" })).getByRole("button", { name });
        expect(numbers()).toEqual(["1", "2", "3", "4", "5", "6", "7", "8", "9", "10"]);

        await user.click(heading("Підписант"));
        await waitFor(() => expect(numbers()).toEqual(["12", "11", "10", "9", "8", "7", "6", "5", "4", "3"]));
        await user.click(heading("№"));
        await waitFor(() => expect(numbers()[0]).toBe("1"));
        await user.click(heading("№"));
        await waitFor(() => expect(numbers()).toEqual(["12", "11", "10", "9", "8", "7", "6", "5", "4", "3"]));
    });

    it("pages hundreds of signatures and finds one by the name or the taxpayer number", async () => {
        mockDocument(
            makeDocument({
                status: "Signed",
                combinedSignatureId: "sig-300",
                signatures: Array.from({ length: 300 }, (_, index) =>
                    makeSignature({
                        id: `sig-${index + 1}`,
                        userId: `user-${index + 1}`,
                        userName: `Підписант ${index + 1}`,
                        certificate: {
                            ...makeSignature().certificate,
                            subjectFullName: `ПІДПИСАНТ НОМЕР${index + 1}`,
                            subjectTaxId: String(3000000000 + index),
                        },
                    }),
                ),
            }),
        );
        const { user } = renderDocument();

        await loaded();
        const numbers = () => signatureRows("Підписи").map((cells) => cells[1]);
        const pages = screen.getByRole("navigation", { name: "Сторінки" });
        expect(numbers()).toEqual(["1", "2", "3", "4", "5", "6", "7", "8", "9", "10"]);
        expect(within(pages).getByText("1–10 з 300")).toBeInTheDocument();

        await user.click(within(pages).getByRole("link", { name: "30" }));
        await waitFor(() => expect(numbers()).toEqual(["291", "292", "293", "294", "295", "296", "297", "298", "299", "300"]));

        // A search starts from its first page and keeps the place each signature has in the document.
        const search = screen.getByRole("searchbox", { name: "Прізвище, ім'я або РНОКПП" });
        await user.type(search, "номер25 підписант{Enter}");
        await waitFor(() => expect(numbers()).toEqual(["25", "250", "251", "252", "253", "254", "255", "256", "257", "258"]));
        await user.clear(search);
        await user.type(search, "3000000041{Enter}");
        await waitFor(() => expect(numbers()).toEqual(["42"]));
        await user.clear(search);
        await user.type(search, "немає такого{Enter}");
        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Очистити пошук" }));
        await waitFor(() => expect(numbers()).toHaveLength(10));
    });

    it("opens a long route at the signer the document waits for and searches it", async () => {
        mockDocument(
            makeDocument({
                status: "InSigning",
                stages: makeStages(
                    24,
                    ...Array.from({ length: 45 }, (_, index) => [
                        makeSigner({
                            userId: `u${index + 1}`,
                            fullName: `Підписант Номер${index + 1}`,
                            position: index === 44 ? "Головний бухгалтер" : "Інженер",
                            status: index < 23 ? "Signed" : "Pending",
                        }),
                    ]),
                ),
            }),
        );
        const { user } = renderDocument();

        await loaded();
        const orders = () => routeRows("Підписант").map((item) => /Номер(\d+)/.exec(item.textContent ?? "")?.[1]);
        expect(screen.getByText("45 етапів · виконано 23 з 45")).toBeInTheDocument();
        expect(orders()).toEqual(["21", "22", "23", "24", "25", "26", "27", "28", "29", "30"]);
        expect(screen.getByText(/Очікується підпис/)).toBeInTheDocument();
        expect(screen.getByText("21–30 з 45")).toBeInTheDocument();

        const next = screen.getByRole("button", { name: "Наступна сторінка" });
        await user.click(next);
        await user.click(next);
        expect(orders()).toEqual(["41", "42", "43", "44", "45"]);
        expect(next).toBeDisabled();
        await user.click(screen.getByRole("button", { name: "Попередня сторінка" }));
        expect(screen.getByText("31–40 з 45")).toBeInTheDocument();

        const search = screen.getByRole("searchbox", { name: "Прізвище або посада" });
        await user.type(search, "бухгалтер{Enter}");
        await waitFor(() => expect(orders()).toEqual(["45"]));
        await user.type(search, "ка{Enter}");
        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();
        // Without the search the route stands again where the document does.
        await user.click(screen.getByRole("button", { name: "Очистити пошук" }));
        await waitFor(() => expect(orders()[0]).toBe("21"));
    });

    it("shows the route with every signer's state", async () => {
        mockDocument(
            makeDocument({
                status: "Rejected",
                stages: makeStages(
                    0,
                    [makeSigner({ userId: "u1", fullName: "Перший Підписант", status: "Signed", decidedAt: "2026-11-03T10:00:00Z" })],
                    [
                        makeSigner({
                            userId: "u2",
                            fullName: "Другий Підписант",
                            position: null,
                            status: "Rejected",
                            decidedAt: "2026-11-04T10:00:00Z",
                            comment: "Невірна дата в пункті 2.",
                        }),
                    ],
                    [makeSigner({ userId: "u3", fullName: "Третій Підписант" })],
                ),
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Перший Підписант")).toBeInTheDocument();
        expect(screen.getByText("Підписує · Підписано · 03.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getByText("Підписує · Відмова · 04.11.2026, 12:00")).toBeInTheDocument();
        // The reason stands once, at the top of the card with the name of who refused.
        expect(screen.getByText("Другий Підписант: Невірна дата в пункті 2.")).toBeInTheDocument();
        expect(screen.getAllByText(/Невірна дата в пункті 2\./)).toHaveLength(1);
        expect(screen.getByText("3 етапи · виконано 1 з 3")).toBeInTheDocument();
        expect(screen.getByText("Третій Підписант")).toBeInTheDocument();
        // A rejected document waits for nobody.
        expect(screen.getByText("Підписує · Не підписано")).toBeInTheDocument();
        expect(screen.queryByText(/Очікується підпис/)).not.toBeInTheDocument();
        expect(screen.getAllByText("Начальник відділу")).toHaveLength(2);
    });

    it.each([
        { status: "InSigning", order: "in turn", states: ["Очікується підпис", "Очікує своєї черги"] },
        { status: "InSigning", order: "at once", states: ["Очікується підпис", "Очікується підпис"] },
        { status: "Draft", order: "in turn", states: ["Ще не надіслано", "Ще не надіслано"] },
    ] as const)("says whom a document ($status, $order) waits for", async ({ status, order, states }) => {
        const people = [
            makeSigner({ userId: "u1", fullName: "Перший Підписант" }),
            makeSigner({ userId: "u2", fullName: "Другий Підписант" }),
        ];
        mockDocument(
            makeDocument({
                status,
                stages: makeStages(status === "Draft" ? 0 : 1, ...(order === "at once" ? [people] : people.map((person) => [person]))),
            }),
        );
        renderDocument();

        await loaded();
        const route = routeRows("Підписант");
        expect(route).toHaveLength(2);
        states.forEach((state, index) => expect(route[index]).toHaveTextContent(state));
        // Only a route of several stages names them, and marks the one the document is on.
        expect(screen.queryAllByRole("heading", { name: /^Етап \d$/ })).toHaveLength(order === "at once" ? 0 : 2);
        expect(screen.queryAllByText("Зараз")).toHaveLength(status === "InSigning" && order === "in turn" ? 1 : 0);
    });

    it("tells what the route asks of everyone and what they answered", async () => {
        mockDocument(
            makeDocument({
                status: "InSigning",
                stages: makeStages(
                    2,
                    [
                        makeSigner({
                            userId: "u1",
                            fullName: "Учасник Перший",
                            role: "Approve",
                            status: "Approved",
                            comment: "Без зауважень.",
                        }),
                        makeSigner({ userId: "u2", fullName: "Учасник Другий", role: "Inform", status: "Informed" }),
                    ],
                    [
                        makeSigner({ userId: "u3", fullName: "Учасник Третій", role: "Acknowledge" }),
                        makeSigner({ userId: "u4", fullName: "Учасник Четвертий", role: "Approve" }),
                    ],
                    [makeSigner({ userId: "u5", fullName: "Учасник П'ятий", role: "Inform" })],
                ),
            }),
        );
        renderDocument();

        await loaded();
        // Those who only get a copy are not counted: nothing is asked of them.
        expect(screen.getByText("3 етапи · виконано 1 з 3")).toBeInTheDocument();
        const rows = routeRows("Учасник");
        [
            "Погоджує · Погоджено",
            "Отримує копію · Копію надіслано",
            "Ознайомлюється · Очікується ознайомлення",
            "Погоджує · Очікується погодження",
            "Отримує копію · Отримає копію, коли відкриється етап",
        ].forEach((text, index) => expect(rows[index]).toHaveTextContent(text));
        expect(rows[0]).toHaveTextContent("Без зауважень.");
        // The format of a signature says nothing of a document nobody signs.
        expect(screen.queryByText("Підпис")).not.toBeInTheDocument();
    });

    it("keeps the reason of a refusal in the route of an archived document", async () => {
        mockDocument(
            makeDocument({
                status: "Archived",
                archivedFrom: "Rejected",
                stages: makeStages(0, [
                    makeSigner({ status: "Rejected", decidedAt: "2026-11-04T10:00:00Z", comment: "Невірна дата в пункті 2." }),
                ]),
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Невірна дата в пункті 2.")).toBeInTheDocument();
        expect(screen.queryByText("Документ відхилено")).not.toBeInTheDocument();
    });

    it("shows no action the server does not allow", async () => {
        mockDocument(makeDocument());
        renderDocument();

        await loaded();
        for (const name of [
            "Підписати",
            "Відмовити",
            "Погодити",
            "Відхилити",
            "Підтвердити ознайомлення",
            "Надіслати на підпис",
            "Відкликати",
            "Перемістити в архів",
            "Повернути з архіву",
            "Анулювати за згодою сторін",
            "Видалити",
        ]) {
            expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
        }

        expect(screen.queryByRole("link", { name: "Редагувати" })).not.toBeInTheDocument();
        expect(screen.queryByText("Документ очікує Вашого підпису")).not.toBeInTheDocument();
    });

    it("shows every action the server allows", async () => {
        mockDocument(
            makeDocument({
                actions: {
                    canEdit: true,
                    canSubmit: true,
                    canWithdraw: true,
                    canSign: true,
                    canReject: true,
                    canApprove: true,
                    canAcknowledge: true,
                    canArchive: true,
                    canRestore: true,
                    canDelete: true,
                    canMoveDeadline: true,
                    canSeal: false,
                    canAnnul: true,
                },
            }),
        );
        renderDocument();

        await loaded();
        for (const name of [
            "Підписати",
            "Відмовити",
            "Погодити",
            "Відхилити",
            "Підтвердити ознайомлення",
            "Надіслати на підпис",
            "Відкликати",
            "Перемістити в архів",
            "Повернути з архіву",
            "Видалити",
        ]) {
            expect(screen.getByRole("button", { name })).toBeInTheDocument();
        }

        expect(screen.getByRole("link", { name: "Редагувати" })).toHaveAttribute("href", "/documents/doc-1/edit");
    });

    it("says who refused and why and leads the editor to the correction first", async () => {
        mockDocument(
            makeDocument({
                status: "Rejected",
                stages: makeStages(0, [makeSigner({ status: "Rejected", comment: "Невірна дата." })]),
                actions: { ...noActions, canEdit: true, canSubmit: true },
            }),
        );
        renderDocument();

        await loaded();
        const alert = screen.getByRole("alert");
        expect(alert).toHaveTextContent("Документ відхилено");
        expect(alert).toHaveTextContent("Коваленко Марія Андріївна: Невірна дата.");
        expect(alert).toHaveTextContent(
            "Виправте документ або надішліть його без змін. Хто вже підписав цей файл, не підписуватиме знову.",
        );
        expect(screen.getByRole("link", { name: "Редагувати" })).toHaveAttribute("data-primary", "true");
        expect(screen.getByRole("button", { name: "Надіслати на підпис" })).not.toHaveAttribute("data-primary");
    });

    it("tells the reason, but no way to fix, to someone who cannot edit the rejected document", async () => {
        mockDocument(
            makeDocument({ status: "Rejected", stages: makeStages(0, [makeSigner({ status: "Rejected", comment: "Невірна дата." })]) }),
        );
        renderDocument();

        await loaded();
        const alert = screen.getByRole("alert");
        expect(alert).toHaveTextContent("Коваленко Марія Андріївна: Невірна дата.");
        expect(alert).not.toHaveTextContent("Виправте документ");
    });

    describe("decisions", () => {
        const sent = "2026-11-02T08:00:00Z";

        it("approves the document as it was sent, with a comment", async () => {
            const loads = mockDocument(
                makeDocument({ status: "InSigning", submittedAt: sent, actions: { ...noActions, canApprove: true } }),
            );
            const calls = mockApi("post", "/api/v1/documents/{id}/approval", 204);
            const { user } = renderDocument();

            await loaded();
            expect(screen.getByText("Документ очікує Вашого погодження")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Погодити" }));
            const question = await dialog("Погодити документ?");
            await user.type(question.getByRole("textbox", { name: /Коментар/ }), "Без зауважень.");
            await user.click(question.getByRole("button", { name: "Погодити" }));

            expect(await screen.findByText("Документ погоджено")).toBeInTheDocument();
            expect(calls.map((call) => call.body)).toEqual([{ submittedAt: sent, comment: "Без зауважень." }]);
            expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
            await waitFor(() => expect(loads).toHaveLength(2));
        });

        it("declines an approval only with a reason", async () => {
            mockDocument(makeDocument({ status: "InSigning", submittedAt: sent, actions: { ...noActions, canApprove: true } }));
            const calls = mockApi("post", "/api/v1/documents/{id}/approval-refusal", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Відхилити" }));
            const question = await dialog("Відхилити документ?");
            await user.click(question.getByRole("button", { name: "Відхилити" }));
            expect(await question.findByText("Вкажіть причину відмови.")).toBeInTheDocument();
            expect(calls).toHaveLength(0);
            await user.type(question.getByRole("textbox", { name: /Причина/ }), "Невірна дата.");
            await user.click(question.getByRole("button", { name: "Відхилити" }));

            await waitFor(() => expect(calls.map((call) => call.body)).toEqual([{ submittedAt: sent, reason: "Невірна дата." }]));
        });

        it("confirms the acknowledgement after a question", async () => {
            mockDocument(makeDocument({ status: "InSigning", submittedAt: sent, actions: { ...noActions, canAcknowledge: true } }));
            const calls = mockApi("post", "/api/v1/documents/{id}/acknowledgement", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Підтвердити ознайомлення" }));
            await user.click((await dialog("Підтвердити ознайомлення?")).getByRole("button", { name: "Підтвердити ознайомлення" }));

            expect(await screen.findByText("Ознайомлення підтверджено")).toBeInTheDocument();
            expect(calls.map((call) => call.body)).toEqual([{ submittedAt: sent }]);
        });

        it("shows the document anew when it has changed since it was opened", async () => {
            const loads = mockDocument(
                makeDocument({ status: "InSigning", submittedAt: sent, actions: { ...noActions, canApprove: true } }),
            );
            mockApi("post", "/api/v1/documents/{id}/approval", () => problem(409, "document_changed", "Документ змінено."));
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Погодити" }));
            await user.click((await dialog("Погодити документ?")).getByRole("button", { name: "Погодити" }));

            expect(await screen.findByText("Документ змінено.")).toBeInTheDocument();
            await waitFor(() => expect(loads).toHaveLength(2));
        });
    });

    describe("status changes", () => {
        const revisions = { revision: 4, annexRevisions: [{ id: "a", revision: 2 }] };

        it.each([
            ["Надіслати на підпис", { status: "InSigning", ...revisions }, "Документ надіслано на підпис", "canSubmit"],
            [
                "Перемістити в архів",
                { status: "Archived" },
                "Документ в архіві. Знайти й повернути його можна на вкладці «Архів».",
                "canArchive",
            ],
        ] as const)(
            "«%s» sets the state at once, without a question; only a sending names what was shown",
            async (button, body, done, action) => {
                const loads = mockDocument(makeDocument({ ...revisions, actions: { ...noActions, [action]: true } }));
                const calls = mockApi("put", "/api/v1/documents/{id}/status", 204);
                const { user } = renderDocument();

                await loaded();
                await user.click(screen.getByRole("button", { name: button }));

                expect(await screen.findByText(done)).toBeInTheDocument();
                expect(calls).toHaveLength(1);
                expect(calls[0]?.path).toBe("/api/v1/documents/doc-1/status");
                expect(calls[0]?.body).toEqual(body);
                expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
                // The card reloads after the change.
                await waitFor(() => expect(loads).toHaveLength(2));
            },
        );

        it("runs one change at a time: the button is busy, the others wait, a double click sends one call", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canSubmit: true, canArchive: true, canDelete: true } }));
            let answer: (response: Response) => void = () => undefined;
            const calls = mockApi("put", "/api/v1/documents/{id}/status", () => new Promise<Response>((resolve) => (answer = resolve)));
            renderDocument();

            await loaded();
            const submit = screen.getByRole("button", { name: "Надіслати на підпис" });
            // Both clicks come before the page is drawn again.
            act(() => {
                submit.click();
                submit.click();
            });

            await waitFor(() => expect(submit).toHaveAttribute("aria-busy", "true"));
            expect(screen.getByRole("button", { name: "Перемістити в архів" })).toBeDisabled();
            expect(screen.getByRole("button", { name: "Видалити" })).toBeDisabled();
            await waitFor(() => expect(calls).toHaveLength(1));
            answer(new Response(null, { status: 204 }));

            expect(await screen.findByText("Документ надіслано на підпис")).toBeInTheDocument();
            await waitFor(() => expect(submit).toBeEnabled());
            expect(calls).toHaveLength(1);
        });

        it("withdraws a document after saying what it means for its signers", async () => {
            const loads = mockDocument(makeDocument({ actions: { ...noActions, canWithdraw: true } }));
            const calls = mockApi("put", "/api/v1/documents/{id}/status", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Відкликати" }));
            const question = await dialog("Відкликати документ?");
            expect(
                question.getByText(
                    "Учасники маршруту більше не бачитимуть його серед документів, що очікують на них. Після змін надішліть документ знову.",
                ),
            ).toBeInTheDocument();
            await user.click(question.getByRole("button", { name: "Відкликати" }));

            expect(await screen.findByText("Документ повернуто в чернетки")).toBeInTheDocument();
            expect(calls.map((call) => call.body)).toEqual([{ status: "Draft" }]);
            await waitFor(() => expect(loads).toHaveLength(2));
        });

        it("withdraws an act of annulment without promising a draft", async () => {
            mockDocument(
                makeDocument({
                    status: "InSigning",
                    actions: { ...noActions, canWithdraw: true },
                    annuls: { id: "doc-9", registrationNumber: "2026/0004", isAnnulled: false },
                }),
            );
            mockApi("put", "/api/v1/documents/{id}/status", 204);
            const { user } = renderDocument();

            await loaded();
            expect(screen.getByText("Акт анулює документ № 2026/0004")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Відкликати" }));
            const question = await dialog("Відкликати акт про анулювання?");
            await user.click(question.getByRole("button", { name: "Відкликати" }));

            expect(await screen.findByText("Акт про анулювання відкликано")).toBeInTheDocument();
            expect(screen.queryByText("Документ повернуто в чернетки")).not.toBeInTheDocument();
        });

        it("restores an archived document at once; the card names the state it gets back", async () => {
            const loads = mockDocument(
                makeDocument({ status: "Archived", archivedFrom: "Signed", actions: { ...noActions, canRestore: true } }),
            );
            const calls = mockApi("post", "/api/v1/documents/{id}/restore", 204);
            const { user } = renderDocument();

            await loaded();
            expect(screen.getByText("Статус до архіву").nextElementSibling).toHaveTextContent("Підписано");
            await user.click(screen.getByRole("button", { name: "Повернути з архіву" }));

            expect(await screen.findByText("Документ повернуто з архіву")).toBeInTheDocument();
            expect(calls.map((call) => call.path)).toEqual(["/api/v1/documents/doc-1/restore"]);
            await waitFor(() => expect(loads).toHaveLength(2));
        });

        it("does nothing when the question is cancelled", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canWithdraw: true } }));
            const calls = mockApi("put", "/api/v1/documents/{id}/status", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Відкликати" }));
            await user.click((await dialog("Відкликати документ?")).getByRole("button", { name: "Скасувати" }));

            await waitFor(() => expect(screen.queryByRole("heading", { name: "Відкликати документ?" })).not.toBeInTheDocument());
            expect(calls).toHaveLength(0);
        });

        it("reads the card again when the document changed meanwhile, and sends only what is shown now", async () => {
            const versions = [3, 4].map((revision) => makeDocument({ revision, actions: { ...noActions, canSubmit: true } }));
            let reads = 0;
            const loads = mockApi("get", "/api/v1/documents/{id}", () => Response.json(versions[reads++] ?? versions[1]));
            const answers = [problem(409, "concurrency", "Дані щойно змінив інший користувач."), new Response(null, { status: 204 })];
            const calls = mockApi("put", "/api/v1/documents/{id}/status", () => answers.shift() as Response);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Надіслати на підпис" }));
            expect(await screen.findByText("Дані щойно змінив інший користувач.")).toBeInTheDocument();
            await waitFor(() => expect(loads).toHaveLength(2));
            await user.click(screen.getByRole("button", { name: "Надіслати на підпис" }));

            expect(await screen.findByText("Документ надіслано на підпис")).toBeInTheDocument();
            expect(calls.map((call) => (call.body as Schemas["DocumentStatusRequestDto"]).revision)).toEqual([3, 4]);
        });

        it("reports the server's refusal", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canSubmit: true } }));
            mockApi("put", "/api/v1/documents/{id}/status", () => problem(409, "no_signers", "Додайте хоча б одного підписанта."));
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Надіслати на підпис" }));

            expect(await screen.findByRole("alert")).toHaveTextContent("Додайте хоча б одного підписанта.");
        });

        it("reports a failure without details with a general message", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canArchive: true } }));
            mockApi("put", "/api/v1/documents/{id}/status", 500);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Перемістити в архів" }));

            expect(await screen.findByRole("alert")).toBeInTheDocument();
        });
    });

    describe("deleting", () => {
        it("deletes after a confirmation and returns to my documents", async () => {
            const author = makeUserRef({ id: "00000000-0000-7000-8000-000000000001" });
            const loads = mockDocument(makeDocument({ author, actions: { ...noActions, canDelete: true } }));
            const calls = mockApi("delete", "/api/v1/documents/{id}", 204);
            const { user, router } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Видалити" }));
            const confirmation = await dialog("Видалити документ?");
            expect(confirmation.getByText("Документ і його файл буде видалено. Відновити їх не можна.")).toBeInTheDocument();
            await user.click(confirmation.getByRole("button", { name: "Видалити" }));

            expect(await screen.findByText("Документ видалено")).toBeInTheDocument();
            expect(await navigatedTo()).toBe("/documents");
            expect(router.state.location.state).toMatchObject({ view: "scope=Authored" });
            expect(calls).toHaveLength(1);
            expect(calls[0]?.path).toBe("/api/v1/documents/doc-1");
            expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
            // The deleted document is not asked for again.
            expect(loads).toHaveLength(1);
        });

        it("keeps the document when the deletion is cancelled", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canDelete: true } }));
            const calls = mockApi("delete", "/api/v1/documents/{id}", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Видалити" }));
            await user.click((await dialog("Видалити документ?")).getByRole("button", { name: "Скасувати" }));

            await waitFor(() => expect(screen.queryByRole("heading", { name: "Видалити документ?" })).not.toBeInTheDocument());
            expect(calls).toHaveLength(0);
            expect(screen.queryByTestId("location")).not.toBeInTheDocument();
        });

        it("reports a failed deletion and stays on the card", async () => {
            mockDocument(makeDocument({ actions: { ...noActions, canDelete: true } }));
            mockApi("delete", "/api/v1/documents/{id}", () => problem(409, "has_signatures", "Підписаний документ не можна видалити."));
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: "Видалити" }));
            await user.click((await dialog("Видалити документ?")).getByRole("button", { name: "Видалити" }));

            expect(await screen.findByRole("alert")).toHaveTextContent("Підписаний документ не можна видалити.");
            expect(screen.queryByTestId("location")).not.toBeInTheDocument();
        });
    });

    describe("rejecting", () => {
        /**
         * Renders a document the user may refuse to sign and opens the refusal dialog.
         * @returns The rendered page and the dialog.
         */
        async function openRejection() {
            const loads = mockDocument(makeDocument({ status: "InSigning", actions: { ...noActions, canReject: true } }));
            const page = renderDocument();
            await loaded();
            await page.user.click(screen.getByRole("button", { name: "Відмовити" }));
            return { ...page, loads, form: await dialog("Відмовити в підписанні?") };
        }

        it("asks for a reason", async () => {
            const calls = mockApi("post", "/api/v1/documents/{id}/rejections", 204);
            const { user, form } = await openRejection();

            expect(form.getByText("Автор побачить причину й зможе виправити документ.")).toBeInTheDocument();
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await form.findByText("Вкажіть причину відмови.")).toBeInTheDocument();
            expect(calls).toHaveLength(0);
        });

        it("does not take a reason of spaces only", async () => {
            const calls = mockApi("post", "/api/v1/documents/{id}/rejections", 204);
            const { user, form } = await openRejection();

            await user.type(form.getByLabelText(/Причина/), "    ");
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await form.findByText("Вкажіть причину відмови.")).toBeInTheDocument();
            expect(calls).toHaveLength(0);
        });

        it("limits the reason to 1000 characters", async () => {
            const calls = mockApi("post", "/api/v1/documents/{id}/rejections", 204);
            const { user, form } = await openRejection();

            const reason = form.getByLabelText(/Причина/);
            expect(reason).toHaveAttribute("maxlength", "1000");
            fireEvent.change(reason, { target: { value: "а".repeat(1001) } });
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await form.findByText("Причина не може бути довшою за 1000 символів.")).toBeInTheDocument();
            expect(calls).toHaveLength(0);
        });

        it("sends the trimmed reason, closes the dialog and reloads the card", async () => {
            const calls = mockApi("post", "/api/v1/documents/{id}/rejections", 204);
            const { user, form, loads } = await openRejection();

            await user.type(form.getByLabelText(/Причина/), "  Невірна дата в пункті 2.  ");
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await screen.findByText("Документ відхилено")).toBeInTheDocument();
            expect(calls[0]?.path).toBe("/api/v1/documents/doc-1/rejections");
            expect(calls[0]?.body).toEqual({ reason: "Невірна дата в пункті 2." });
            expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
            await waitFor(() => expect(screen.queryByRole("heading", { name: "Відмовити в підписанні?" })).not.toBeInTheDocument());
            await waitFor(() => expect(loads).toHaveLength(2));
        });

        it("reports a failed refusal and keeps the dialog open", async () => {
            mockApi("post", "/api/v1/documents/{id}/rejections", () => problem(503, "database_busy", "Сервер зайнятий. Спробуйте ще раз."));
            const { user, form } = await openRejection();

            await user.type(form.getByLabelText(/Причина/), "Причина");
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await screen.findByRole("alert")).toHaveTextContent("Сервер зайнятий. Спробуйте ще раз.");
            expect(screen.getByRole("heading", { name: "Відмовити в підписанні?" })).toBeInTheDocument();
            expect(form.getByLabelText(/Причина/)).toHaveValue("Причина");
        });

        it("closes the dialog and shows the document anew when the refusal no longer applies", async () => {
            mockApi("post", "/api/v1/documents/{id}/rejections", () => problem(409, "not_your_turn", "Зараз не Ваша черга."));
            const { user, form, loads } = await openRejection();

            await user.type(form.getByLabelText(/Причина/), "Причина");
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await screen.findByText("Зараз не Ваша черга.")).toBeInTheDocument();
            await waitFor(() => expect(screen.queryByRole("heading", { name: "Відмовити в підписанні?" })).not.toBeInTheDocument());
            await waitFor(() => expect(loads).toHaveLength(2));
        });

        it("closes the dialog with «Скасувати»", async () => {
            const { user, form } = await openRejection();

            await user.click(form.getByRole("button", { name: "Скасувати" }));

            await waitFor(() => expect(screen.queryByRole("heading", { name: "Відмовити в підписанні?" })).not.toBeInTheDocument());
        });
    });

    describe("signing", () => {
        /**
         * Renders a document awaiting the user's signature.
         * @returns The rendered page and the recorded loads.
         */
        async function renderSignable() {
            const loads = mockDocument(makeDocument({ status: "InSigning", actions: { ...noActions, canSign: true } }));
            const page = renderDocument();
            await loaded();
            return { ...page, loads };
        }

        it("invites the user to sign", async () => {
            await renderSignable();

            expect(screen.getByText("Документ очікує Вашого підпису")).toBeInTheDocument();
            expect(screen.queryByRole("heading", { name: "Підписання документа" })).not.toBeInTheDocument();
        });

        it("draws no wizard until the dialog opens, then passes the document with its registered SHA-256", async () => {
            const { user } = await renderSignable();

            // A reader of the card never loads the signing code: the wizard appears with its window.
            expect(wizardProps).toHaveLength(0);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            const signing = await signingWindow();
            expect(signing.getByText("№ 2026/0001 · order.pdf")).toBeInTheDocument();
            expect(signing.getByTestId("wizard")).toHaveAttribute("data-active", "true");
            expect(wizardProps.at(-1)?.target).toEqual({
                kind: "document",
                documentId: "doc-1",
                title: "Про затвердження графіка відпусток",
                fileName: "order.pdf",
                sha256: "ab".repeat(32),
                isPdf: true,
                seal: false,
            });
        });

        it("cannot be closed while the signature is being made", async () => {
            const { user } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await signingWindow();
            await user.click(signing.getByRole("button", { name: "wizard busy" }));
            expect(signing.getByRole("button", { name: "Закрити" })).toBeDisabled();

            await user.click(signing.getByRole("button", { name: "wizard idle" }));
            expect(signing.getByRole("button", { name: "Закрити" })).toBeEnabled();
            await user.click(signing.getByRole("button", { name: "Закрити" }));
            await waitFor(() => expect(screen.queryByRole("heading", { name: "Підписання документа" })).not.toBeInTheDocument());
            expect(wizardProps.at(-1)?.active).toBe(false);
        });

        it("keeps the window with the result after signing, even when nothing is left to sign", async () => {
            const { user } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await signingWindow();
            expect(signing.queryByRole("button", { name: "Готово" })).not.toBeInTheDocument();
            // The signature ends the right to sign: the card read again says so.
            const loads = mockDocument(makeDocument({ status: "Signed" }));
            await user.click(signing.getByRole("button", { name: "wizard signed" }));

            await waitFor(() => expect(loads).toHaveLength(1));
            await waitFor(() => expect(screen.queryByText("Документ очікує Вашого підпису")).not.toBeInTheDocument());
            expect(screen.getByRole("heading", { name: "Підписання документа" })).toBeInTheDocument();
            expect(wizardMounts.count).toBe(1);
            // The wizard names the result itself: no notification beside it.
            expect(screen.queryByText("Документ підписано")).not.toBeInTheDocument();

            await user.click(screen.getByRole("button", { name: "Готово" }));
            await waitFor(() => expect(screen.queryByRole("heading", { name: "Підписання документа" })).not.toBeInTheDocument());
        });

        it("starts with a fresh wizard after a closed result", async () => {
            const { user } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await signingWindow();
            await user.click(signing.getByRole("button", { name: "wizard signed" }));
            await user.click(await signing.findByRole("button", { name: "Готово" }));

            await waitFor(() => expect(wizardMounts.count).toBe(2));
            expect(wizardProps.at(-1)?.active).toBe(false);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            expect((await signingWindow()).queryByRole("button", { name: "Готово" })).not.toBeInTheDocument();
        });

        it("leads from the result to the next documents to sign", async () => {
            const { user, router } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await signingWindow();
            await user.click(signing.getByRole("button", { name: "wizard signed" }));
            await user.click(await signing.findByRole("link", { name: "До документів, що очікують на мене" }));

            expect(await navigatedTo()).toBe("/documents");
            expect(router.state.location.state).toMatchObject({ view: "scope=AwaitingMe" });
        });
    });

    describe("with annexes", () => {
        it("lists the annexes with their progress, file and card", async () => {
            mockDocument(makeDocument({ status: "InSigning", annexCount: 2 }));
            mockApi("get", "/api/v1/documents/{id}/annexes", [
                makeAnnex("a", { canSign: false, signedCount: 1 }),
                makeAnnex("b", { canSign: false, signedCount: 1, combinedSignatureId: "sig-7" }),
            ]);
            renderDocument();
            await loaded();

            expect(await screen.findByRole("link", { name: "Наказ a" })).toHaveAttribute("href", "/documents/a");
            expect(screen.getAllByText("Підписано: 1 з 2")).toHaveLength(2);
            expect(screen.getByRole("link", { name: /^Завантажити\s*: Наказ a$/ })).toHaveAttribute(
                "href",
                expect.stringMatching(/\/documents\/a\/file$/),
            );
            expect(screen.getByRole("link", { name: /^Завантажити з підписами\s*: Наказ b$/ })).toHaveAttribute(
                "href",
                expect.stringMatching(/\/documents\/b\/signatures\/sig-7\/file$/),
            );
            expect(screen.queryByRole("button", { name: "Підписати" })).not.toBeInTheDocument();
        });

        it("offers to sign the rest when a part is signed already", async () => {
            mockDocument(makeDocument({ status: "InSigning", annexCount: 2 }));
            mockApi("get", "/api/v1/documents/{id}/annexes", [makeAnnex("a", { canSign: false }), makeAnnex("b")]);
            const { user } = renderDocument();
            await loaded();

            expect(await screen.findByText("Ви підписали не все")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Підписати решту" }));
            expect(await screen.findByRole("heading", { name: "Підписання документа з додатками" })).toBeInTheDocument();
            expect(wizardProps).toHaveLength(0);
        });

        it("leads from an annex to the document it is signed with", async () => {
            mockDocument(
                makeDocument({
                    status: "InSigning",
                    actions: { ...noActions, canSign: true },
                    mainDocument: { id: "doc-0", registrationNumber: "2026/0000", title: "Договір оренди" },
                }),
            );
            renderDocument();
            await loaded();

            expect(screen.getByRole("link", { name: "Додаток до «Договір оренди»" })).toHaveAttribute("href", "/documents/doc-0");
            expect(screen.getByRole("link", { name: "Підписати разом із документом" })).toHaveAttribute("href", "/documents/doc-0");
            expect(screen.queryByRole("button", { name: "Підписати" })).not.toBeInTheDocument();
        });
    });

    it("shows an imported document with the verdicts on its signatures and without a route", async () => {
        mockDocument(makeDocument({ status: "Signed", origin: "Imported" }));
        mockApi("get", "/api/v1/documents/{id}/import", {
            importedBy: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
            importedAt: "2026-11-05T08:00:00Z",
            checkedAt: "2026-11-05T08:00:00Z",
            documentDate: "2025-03-01",
            fileName: "contract.asice",
            fileSize: 4096,
            fileSha256: "ef".repeat(32),
            format: "AsicE",
            canRecheck: true,
            signatures: [
                {
                    signerName: "КОВАЛЕНКО МАРІЯ АНДРІЇВНА",
                    organization: null,
                    taxId: "******5555",
                    issuer: "КНЕДП ДПС",
                    serialNumber: "58E2D9E7F900DD6E",
                    validFrom: "2024-01-01T00:00:00Z",
                    validTo: "2025-01-01T00:00:00Z",
                    isSeal: false,
                    level: "B-B",
                    signedAt: null,
                    timeSource: "None",
                    verdict: "Indeterminate",
                    reason: "NotInForce",
                },
            ],
            europeanReports: null,
        });
        const checks = mockApi("post", "/api/v1/documents/{id}/import/checks", 204);
        const { user } = renderDocument();
        await loaded();

        expect(screen.getByText("Імпортований документ")).toBeInTheDocument();
        expect(await screen.findByText("Підтверджено не все")).toBeInTheDocument();
        expect(screen.getByText(/ніщо не доводить, що підпис зроблено, поки він діяв/)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити з підписами" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/import/file",
        );
        // The word of a signature the cabinet itself accepted.
        expect(screen.queryByText("Перевірено")).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Перевірити знову" }));

        expect(await screen.findByText("Підписи перевірено знову")).toBeInTheDocument();
        expect(checks).toHaveLength(1);
    });

    it("shows what the report by the EU trusted lists concluded as the report's own words, with both reports", async () => {
        mockDocument(makeDocument({ status: "Signed", origin: "Imported" }));
        const signature = {
            organization: null,
            taxId: null,
            issuer: "QTSP CA",
            serialNumber: "1A",
            validFrom: "2024-01-01T00:00:00Z",
            validTo: "2028-01-01T00:00:00Z",
            isSeal: false,
            level: "B-LT",
            signedAt: "2026-11-01T08:00:00Z",
            timeSource: "TimeStamp",
            verdict: "Indeterminate",
            reason: "UnknownIssuer",
        } as const;
        mockApi("get", "/api/v1/documents/{id}/import", {
            importedBy: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
            importedAt: "2026-11-05T08:00:00Z",
            checkedAt: "2026-11-05T08:00:00Z",
            documentDate: null,
            fileName: "contract.pdf",
            fileSize: 4096,
            fileSha256: "ef".repeat(32),
            format: "PAdES",
            canRecheck: false,
            signatures: [
                {
                    ...signature,
                    signerName: "MARIA EXAMPLE",
                    european: {
                        state: "Made",
                        indication: "TOTAL_PASSED",
                        subIndication: null,
                        qualification: "QESig",
                        level: "PAdES-BASELINE-LT",
                        signedAt: "2026-11-01T08:00:00Z",
                        timeSource: "TimeStamp",
                    },
                },
                {
                    ...signature,
                    signerName: "JOHN EXAMPLE",
                    serialNumber: "1B",
                    european: {
                        state: "NotMade",
                        indication: null,
                        subIndication: null,
                        qualification: null,
                        level: null,
                        signedAt: null,
                        timeSource: null,
                    },
                },
            ],
            europeanReports: {
                madeAt: "2026-11-05T08:00:00Z",
                listsAt: "2026-11-05T06:00:00Z",
                etsiSize: 20480,
                pdfSize: 40960,
            },
        });
        renderDocument();
        await loaded();

        expect(await screen.findByText("За списками довіри ЄС звіт перевірки визначив: TOTAL_PASSED")).toBeInTheDocument();
        expect(screen.getByText("QESig")).toBeInTheDocument();
        expect(screen.getByText("Перевірку за списками довіри ЄС не виконано.")).toBeInTheDocument();
        // The cabinet's own verdict stays what it was.
        expect(screen.getAllByText("Підтверджено не все")).toHaveLength(2);
        expect(screen.queryByText("Перевірено")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Звіт у PDF" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/import/european-reports/pdf",
        );
        expect(screen.getByRole("link", { name: "Звіт ETSI в XML" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/import/european-reports/etsi",
        );
    });
});
