import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { SigningWizardProps } from "@/shared/signing/SigningWizard";
import { Permissions } from "@/shared/session/session";
import { sha256 } from "@/shared/signing/formats";
import { makeUser, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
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

vi.mock("@/shared/pdf/pdfDocument", async (original) => ({
    ...(await original<typeof import("@/shared/pdf/pdfDocument")>()),
    openPdf: (bytes: ArrayBuffer) => {
        viewed.push(bytes);
        return new Promise(() => undefined);
    },
}));

afterEach(() => {
    viewed.length = 0;
    wizardProps.length = 0;
    wizardMounts.count = 0;
});

/** No action allowed. */
const noActions: Schemas["DocumentActionsDto"] = {
    canEdit: false,
    canSubmit: false,
    canWithdraw: false,
    canSign: false,
    canReject: false,
    canArchive: false,
    canRestore: false,
    canDelete: false,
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
        ...overrides,
    };
}

/**
 * A signer of the route.
 * @param overrides Changed fields.
 * @returns The signer.
 */
function makeSigner(overrides: Partial<Schemas["DocumentSignerItemDto"]> = {}): Schemas["DocumentSignerItemDto"] {
    return {
        userId: "user-2",
        fullName: "Коваленко Марія Андріївна",
        position: "Начальник відділу",
        order: 1,
        status: "Pending",
        decidedAt: null,
        comment: null,
        photoId: null,
        ...overrides,
    };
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
        kind: "Order",
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK" },
        status: "Draft",
        archivedFrom: null,
        signingMode: "Sequential",
        author: makeUserRef({ id: "user-1", fullName: "Шевченко Тарас Григорович" }),
        unit: { id: "unit-1", name: "Відділ кадрів" },
        file: { fileName: "order.pdf", contentType: "application/pdf", size: 2048, sha256: "ab".repeat(32), isPdf: true },
        createdAt: "2026-11-01T09:30:00Z",
        submittedAt: null,
        completedAt: null,
        signers: [],
        signatures: [],
        actions: noActions,
        combinedSignatureId: null,
        annulledSignatures: [],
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

describe("DocumentPage", () => {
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

    it("offers only the download of a file that is no PDF", async () => {
        const base = makeDocument();
        mockDocument({ ...base, file: { ...base.file, fileName: "order.docx", isPdf: false } });
        renderDocument();
        await loaded();

        expect(screen.queryByRole("button", { name: "Переглянути" })).not.toBeInTheDocument();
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
        expect(screen.getByText("Документ не існує або у Вас немає до нього доступу.")).toBeInTheDocument();
        // The answer is the page's own state, not a failure: no toast.
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "До документів" }));
        expect(await navigatedTo()).toBe("/documents");
    });

    it("loads the document by the id of the address", async () => {
        const calls = mockDocument(makeDocument());
        renderDocument();

        await loaded();
        expect(calls[0]?.path).toBe("/api/v1/documents/doc-1");
    });

    it("shows the header with the number, the state and the kind", async () => {
        mockDocument(makeDocument({ status: "Signed", kind: "Contract" }));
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

    it("lists the details of the document", async () => {
        mockDocument(
            makeDocument({
                kind: "Memo",
                signingMode: "Parallel",
                submittedAt: "2026-11-02T08:00:00Z",
                description: "Графік на 2027 рік.",
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Реєстраційний номер").nextElementSibling).toHaveTextContent("2026/0001");
        // The kind is in the header and the order of signing in the route: neither is repeated.
        expect(screen.queryByText("Вид")).not.toBeInTheDocument();
        expect(screen.queryByText("Порядок підписання")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відділ кадрів" })).toHaveAttribute("href", "/structure/unit-1");
        expect(screen.getByText("Автор").nextElementSibling).toHaveTextContent("Шевченко Тарас Григорович");
        expect(screen.getByText("Створено").nextElementSibling).toHaveTextContent("01.11.2026, 11:30");
        expect(screen.getByText("Надіслано на підпис").nextElementSibling).toHaveTextContent("02.11.2026, 10:00");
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

    it("says there are no signers yet and shows no empty card of signatures", async () => {
        mockDocument(makeDocument());
        renderDocument();

        await loaded();
        expect(screen.queryByRole("heading", { name: "Підписи" })).not.toBeInTheDocument();
        expect(screen.queryByText("Надіслано на підпис")).not.toBeInTheDocument();
        expect(screen.getByText("Підписантів не додано")).toBeInTheDocument();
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
        expect(screen.getByText("КОВАЛЕНКО МАРІЯ АНДРІЇВНА")).toBeInTheDocument();
        expect(screen.getByText("CAdES-X Long (повні дані ЦСК) · окремо від даних (зовнішній) · 03.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getAllByText(/КНЕДП ДПС · сертифікат №/)[0]).toHaveTextContent(
            "КНЕДП ДПС · сертифікат № 58E2D9E7F900DD6E · 1234567890",
        );
        expect(screen.getByText("PAdES · з даними (внутрішній) · 03.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getByText("Перевірено сервером: підпис, документ і кваліфікований сертифікат")).toBeInTheDocument();
        expect(screen.getByText("Не перевірено сервером: прийнято без криптографічної перевірки")).toBeInTheDocument();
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
                signature: { format: "AsicE", packaging: "Enveloped", level: "B-LT" },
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
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("ASiC-E XAdES-B-LT")).toBeInTheDocument();
        // A level stored by an earlier version follows the format's name as it is.
        expect(screen.getByText("CAdES B-LT · окремо від даних (зовнішній) · 03.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getByText("CAdES-T · 03.11.2026, 12:00 · order-v1.pdf")).toBeInTheDocument();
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
                    },
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByRole("heading", { name: "Анульовані підписи" })).toBeInTheDocument();
        expect(screen.getByText("Анульовано 04.11.2026, 12:00: файл документа замінено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Підписана версія" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/annulled-signatures/ann-1/document",
        );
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
    });

    it("shows the signing route with every signer's state", async () => {
        mockDocument(
            makeDocument({
                status: "Rejected",
                signers: [
                    makeSigner({ userId: "u1", fullName: "Перший Підписант", status: "Signed", decidedAt: "2026-11-03T10:00:00Z" }),
                    makeSigner({
                        userId: "u2",
                        order: 2,
                        fullName: "Другий Підписант",
                        position: null,
                        status: "Rejected",
                        decidedAt: "2026-11-04T10:00:00Z",
                        comment: "Невірна дата в пункті 2.",
                    }),
                    makeSigner({ userId: "u3", order: 3, fullName: "Третій Підписант" }),
                ],
            }),
        );
        renderDocument();

        await loaded();
        expect(screen.getByText("Перший Підписант")).toBeInTheDocument();
        expect(screen.getByText("Підписано · 03.11.2026, 12:00")).toBeInTheDocument();
        expect(screen.getByText("Відмова · 04.11.2026, 12:00")).toBeInTheDocument();
        // The reason stands once, at the top of the card with the name of who refused.
        expect(screen.getByText("Другий Підписант: Невірна дата в пункті 2.")).toBeInTheDocument();
        expect(screen.getAllByText(/Невірна дата в пункті 2\./)).toHaveLength(1);
        expect(screen.getByText("Послідовно · підписали 1 з 3")).toBeInTheDocument();
        expect(screen.getByText("Третій Підписант")).toBeInTheDocument();
        // A rejected document waits for nobody.
        expect(screen.getByText("Не підписано")).toBeInTheDocument();
        expect(screen.queryByText("Очікується підпис")).not.toBeInTheDocument();
        expect(screen.getAllByText("Начальник відділу")).toHaveLength(2);
    });

    it.each([
        { status: "InSigning", signingMode: "Sequential", states: ["Очікується підпис", "Очікує своєї черги"] },
        { status: "InSigning", signingMode: "Parallel", states: ["Очікується підпис", "Очікується підпис"] },
        { status: "Draft", signingMode: "Sequential", states: ["Ще не надіслано", "Ще не надіслано"] },
    ] as const)("says whom a document ($status, $signingMode) waits for", async ({ status, signingMode, states }) => {
        mockDocument(
            makeDocument({
                status,
                signingMode,
                signers: [
                    makeSigner({ userId: "u1", fullName: "Перший Підписант" }),
                    makeSigner({ userId: "u2", order: 2, fullName: "Другий Підписант" }),
                ],
            }),
        );
        renderDocument();

        await loaded();
        const route = screen.getAllByRole("listitem").filter((item) => item.textContent?.includes("Підписант"));
        expect(route).toHaveLength(2);
        states.forEach((state, index) => expect(route[index]).toHaveTextContent(state));
        // Only a route signed in turn is a numbered list.
        expect(route[0]?.parentElement?.tagName).toBe(signingMode === "Parallel" ? "UL" : "OL");
        expect(route[1]?.textContent?.startsWith("2")).toBe(signingMode === "Sequential");
    });

    it("keeps the reason of a refusal in the route of an archived document", async () => {
        mockDocument(
            makeDocument({
                status: "Archived",
                archivedFrom: "Rejected",
                signers: [makeSigner({ status: "Rejected", decidedAt: "2026-11-04T10:00:00Z", comment: "Невірна дата в пункті 2." })],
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
            "Надіслати на підпис",
            "Відкликати",
            "Перемістити в архів",
            "Повернути з архіву",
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
                    canArchive: true,
                    canRestore: true,
                    canDelete: true,
                },
            }),
        );
        renderDocument();

        await loaded();
        for (const name of [
            "Підписати",
            "Відмовити",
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
                signers: [makeSigner({ status: "Rejected", comment: "Невірна дата." })],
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
        mockDocument(makeDocument({ status: "Rejected", signers: [makeSigner({ status: "Rejected", comment: "Невірна дата." })] }));
        renderDocument();

        await loaded();
        const alert = screen.getByRole("alert");
        expect(alert).toHaveTextContent("Коваленко Марія Андріївна: Невірна дата.");
        expect(alert).not.toHaveTextContent("Виправте документ");
    });

    describe("status changes", () => {
        it.each([
            ["Надіслати на підпис", "InSigning", "Документ надіслано на підпис", "canSubmit"],
            ["Перемістити в архів", "Archived", "Документ переміщено в архів. Він на вкладці «Архів».", "canArchive"],
        ] as const)("«%s» sets the state %s at once, without a question", async (button, status, done, action) => {
            const loads = mockDocument(makeDocument({ actions: { ...noActions, [action]: true } }));
            const calls = mockApi("put", "/api/v1/documents/{id}/status", 204);
            const { user } = renderDocument();

            await loaded();
            await user.click(screen.getByRole("button", { name: button }));

            expect(await screen.findByText(done)).toBeInTheDocument();
            expect(calls).toHaveLength(1);
            expect(calls[0]?.path).toBe("/api/v1/documents/doc-1/status");
            expect(calls[0]?.body).toEqual({ status });
            expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
            // The card reloads after the change.
            await waitFor(() => expect(loads).toHaveLength(2));
        });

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
                question.getByText("Підписанти більше не бачитимуть його серед документів на підпис. Після змін надішліть документ знову."),
            ).toBeInTheDocument();
            await user.click(question.getByRole("button", { name: "Відкликати" }));

            expect(await screen.findByText("Документ повернуто в чернетки")).toBeInTheDocument();
            expect(calls.map((call) => call.body)).toEqual([{ status: "Draft" }]);
            await waitFor(() => expect(loads).toHaveLength(2));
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
            mockDocument(makeDocument({ author, actions: { ...noActions, canDelete: true } }));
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
            mockApi("post", "/api/v1/documents/{id}/rejections", () => problem(409, "not_your_turn", "Зараз не Ваша черга."));
            const { user, form } = await openRejection();

            await user.type(form.getByLabelText(/Причина/), "Причина");
            await user.click(form.getByRole("button", { name: "Відмовити" }));

            expect(await screen.findByRole("alert")).toHaveTextContent("Зараз не Ваша черга.");
            expect(screen.getByRole("heading", { name: "Відмовити в підписанні?" })).toBeInTheDocument();
            expect(form.getByLabelText(/Причина/)).toHaveValue("Причина");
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

        it("keeps the wizard inactive until the dialog opens, then passes the document with its registered SHA-256", async () => {
            const { user } = await renderSignable();

            expect(wizardProps.at(-1)?.active).toBe(false);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            const signing = await dialog("Підписання документа");
            expect(signing.getByText("№ 2026/0001 · order.pdf")).toBeInTheDocument();
            expect(signing.getByTestId("wizard")).toHaveAttribute("data-active", "true");
            expect(wizardProps.at(-1)?.target).toEqual({
                kind: "document",
                documentId: "doc-1",
                title: "Про затвердження графіка відпусток",
                fileName: "order.pdf",
                sha256: "ab".repeat(32),
                isPdf: true,
            });
        });

        it("cannot be closed while the signature is being made", async () => {
            const { user } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await dialog("Підписання документа");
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
            const signing = await dialog("Підписання документа");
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
            const signing = await dialog("Підписання документа");
            await user.click(signing.getByRole("button", { name: "wizard signed" }));
            await user.click(await signing.findByRole("button", { name: "Готово" }));

            await waitFor(() => expect(wizardMounts.count).toBe(2));
            expect(wizardProps.at(-1)?.active).toBe(false);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            expect((await dialog("Підписання документа")).queryByRole("button", { name: "Готово" })).not.toBeInTheDocument();
        });

        it("leads from the result to the next documents to sign", async () => {
            const { user, router } = await renderSignable();

            await user.click(screen.getByRole("button", { name: "Підписати" }));
            const signing = await dialog("Підписання документа");
            await user.click(signing.getByRole("button", { name: "wizard signed" }));
            await user.click(await signing.findByRole("link", { name: "До документів на підпис" }));

            expect(await navigatedTo()).toBe("/documents");
            expect(router.state.location.state).toMatchObject({ view: "scope=AwaitingMe" });
        });
    });
});
