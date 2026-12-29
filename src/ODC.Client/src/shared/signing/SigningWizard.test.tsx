import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { makeProfile, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem, server } from "@/test/server";
import {
    chooseFormat,
    chooseOption,
    expectFormat,
    FakeSigningClient,
    formatChoice,
    formatsOffered,
    makeKeyCertificates,
    makeKeyOwner,
    optionsOf,
    resetSigning,
    signing,
    signingCommands,
    type SigningCall,
} from "@/test/signing";
import type { KeyOwner } from "./client";
import { sha256 } from "./formats";
import { keyIdleLimit } from "./keyIdle";
import { SigningWizard, type SigningTarget } from "./SigningWizard";

// The worker with the IIT library cannot run in a test: the client is a fake that answers like it (@/test/signing).
vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/** The bytes the viewer was given, newest last (pdf.js cannot draw in a test: shared/pdf has its own). */
const viewed: ArrayBuffer[] = [];

vi.mock("@/shared/pdf/pdfDocument", async (original) => ({
    ...(await original<typeof import("@/shared/pdf/pdfDocument")>()),
    openPdf: (bytes: ArrayBuffer) => {
        viewed.push(bytes);
        return new Promise(() => undefined);
    },
}));

/** The content of the stored document. */
const documentText = "%PDF-1.7 наказ";

/** The content of the newest signed version. */
const signedText = "%PDF-1.7 наказ + підпис";

/**
 * The SHA-256 of a text, as the server registers it.
 * @param value The text.
 * @returns The lower-case hex digest.
 */
async function hashOf(value: string): Promise<string> {
    return sha256(new TextEncoder().encode(value).buffer);
}

/**
 * A signing session as the server grants it.
 * @param overrides The fields to change.
 * @returns The session.
 */
function makeSession(overrides: Partial<Schemas["SigningSessionDto"]> = {}): Schemas["SigningSessionDto"] {
    return {
        baseSignatureId: null,
        baseSha256: null,
        profile: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        signatureCount: 0,
        turnExpiresAt: "2026-12-01T10:10:00Z",
        seal: null,
        ...overrides,
    };
}

/**
 * The document to sign.
 * @param documentId Its identifier.
 * @returns The target.
 */
async function documentTarget(documentId = "d1"): Promise<SigningTarget> {
    return { kind: "document", documentId, title: "Наказ № 5", fileName: "order.pdf", sha256: await hashOf(documentText), isPdf: true };
}

/**
 * Hosts the wizard with a button that hides it, as the signing dialog does.
 * @param props The props.
 * @param props.target What is signed.
 * @param props.onSigned Called after the signature was stored.
 * @returns The wizard.
 */
function Host({ target, onSigned }: { readonly target: SigningTarget; readonly onSigned?: () => void }) {
    const [active, setActive] = useState(true);
    return (
        <>
            <button type="button" onClick={() => setActive(false)}>
                Закрити вікно
            </button>
            <SigningWizard target={target} active={active} onSigned={onSigned} />
        </>
    );
}

/**
 * Picks files in a file drop zone found by its title.
 * @param title The zone's title.
 * @param files The files.
 */
function pick(title: string, ...files: File[]): void {
    const input = screen.getByText(title).closest("label")?.querySelector('input[type="file"]');
    if (!(input instanceof HTMLInputElement)) {
        throw new Error(`No file input under "${title}".`);
    }

    fireEvent.change(input, { target: { files } });
}

/**
 * Finds a folding panel by its title.
 * @param title The title.
 * @returns The panel.
 */
function panel(title: string): HTMLDetailsElement {
    const details = screen.getByText(title).closest("details");
    if (!details) {
        throw new Error(`No folding panel "${title}".`);
    }

    return details;
}

/**
 * A promise a test settles itself: it holds an answer of the server back.
 * @returns The promise and what settles it.
 */
function gate(): { readonly opened: Promise<void>; readonly open: () => void } {
    let open: () => void = () => undefined;
    const opened = new Promise<void>((resolve) => {
        open = resolve;
    });
    return { opened, open: () => open() };
}

/**
 * Checks that nothing asks for a key and nothing can be signed.
 */
function expectNoKeyForm(): void {
    expect(screen.queryByText("Оберіть файл ключа")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Пароль ключа")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
}

/**
 * Reads the test key.
 * @param user The user.
 */
async function readKey(user: ReturnType<typeof renderPage>["user"]): Promise<void> {
    pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
    await user.type(screen.getByLabelText("Пароль ключа"), "secret");
    await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
    expect(await screen.findByText("Шевченко Тарас Григорович")).toBeInTheDocument();
}

/**
 * Finds the window that shows the statement binding the taxpayer number.
 * @returns The dialog.
 */
async function statementDialog(): Promise<HTMLElement> {
    const heading = await screen.findByRole("heading", { name: "Підписати заяву про РНОКПП?" });
    const dialog = heading.closest("dialog");
    if (!dialog) {
        throw new Error("The statement is not in a dialog.");
    }

    return dialog;
}

/**
 * Agrees to sign the statement binding the taxpayer number: ticks that it was read and signs it.
 * @param user The user.
 * @returns The text the window showed.
 */
async function signStatement(user: ReturnType<typeof renderPage>["user"]): Promise<string | null> {
    const dialog = within(await statementDialog());
    const shown = dialog.getByLabelText("Текст заяви").textContent;
    await user.click(dialog.getByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
    await user.click(dialog.getByRole("button", { name: "Підписати заяву" }));
    return shown;
}

/**
 * Encodes a text as the server sends the statement: its UTF-8 bytes in base64.
 * @param text The text.
 * @returns The base64.
 */
function statementData(text: string): string {
    return btoa(String.fromCharCode(...new TextEncoder().encode(text)));
}

/**
 * The limits of keeping signed files, as the server answers them by default.
 * @param overrides The fields to change.
 * @returns The limits.
 */
function limits(overrides: Partial<Schemas["SignedFileLimitsDto"]> = {}): Schemas["SignedFileLimitsDto"] {
    return {
        usedBytes: 0,
        quotaBytes: 250 * 1024 * 1024,
        maxFilesBytes: 60 * 1024 * 1024,
        maxSignatureBytes: 64 * 1024 * 1024,
        maxFiles: 50,
        ...overrides,
    };
}

/**
 * The sign call the wizard made.
 * @returns The call.
 */
function signCall(): Extract<SigningCall, { command: "sign" }> {
    const call = signing.calls.find((entry) => entry.command === "sign");
    if (call?.command !== "sign") {
        throw new Error("The wizard did not sign.");
    }

    return call;
}

describe("SigningWizard", () => {
    // Whether the wizard holds a turn to sign: its last answered turn request took one, and no stored signature ended it.
    let holdsTurn = false;

    /**
     * Follows the answered requests of the wizard that take or end its turn.
     * @param event The answered request.
     * @param event.request The request.
     * @param event.response The answer.
     */
    function followTurn({ request, response }: { request: Request; response: Response }): void {
        const path = new URL(request.url).pathname;
        if (path.endsWith("/signing-session")) {
            holdsTurn = request.method === "POST" && response.ok;
        } else if (path.endsWith("/signatures") && request.method === "POST" && response.ok) {
            holdsTurn = false;
        }
    }

    beforeEach(() => {
        resetSigning();
        holdsTurn = false;
        // The strip above the steps reads the state of the taxpayer number: bound unless a test says otherwise.
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        server.events.on("response:mocked", followTurn);
    });

    // A wizard that still holds the turn gives it up when it unmounts (a keepalive DELETE): answer that request and wait
    // for it before the handlers are reset (this hook runs before the one of the setup file).
    afterEach(async () => {
        const releases = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
        const held = holdsTurn;
        cleanup();
        if (held) {
            await waitFor(() => expect(releases).toHaveLength(1));
        }

        server.events.removeListener("response:mocked", followTurn);
    });

    describe("the state of the РНОКПП above the steps", () => {
        /**
         * The strip with the state of the number.
         * @returns The strip.
         */
        async function findStrip(): Promise<HTMLElement> {
            return await screen.findByRole("group", { name: "РНОКПП" });
        }

        it("says before any file is chosen that the number is confirmed, and keeps saying it on every step", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            const strip = within(await findStrip());
            expect(strip.getByText("Підтверджено")).toBeInTheDocument();
            expect(strip.getByText("закінчується на 7899")).toBeInTheDocument();
            expect(screen.queryByText("1234567899")).not.toBeInTheDocument();
            expect(strip.queryByRole("link")).not.toBeInTheDocument();

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByText("Підтверджено")).toBeVisible();
        });

        it("tells of an unconfirmed number what will be asked, for files and for a document", async () => {
            mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899" }));
            renderPage(<Host target={{ kind: "files" }} />);
            let strip = within(await findStrip());
            expect(strip.getByText("Не підтверджено")).toBeInTheDocument();
            expect(strip.getByText(/Підписати файли можна вже зараз/)).toBeInTheDocument();
            expect(strip.queryByRole("link")).not.toBeInTheDocument();
            cleanup();

            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            renderPage(<Host target={await documentTarget()} />);
            strip = within(await findStrip());
            expect(strip.getByText("Не підтверджено")).toBeInTheDocument();
            expect(strip.getByText(/Перед підписом кабінет покаже коротку заяву/)).toBeInTheDocument();
            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
        });

        it("leads to the profile when the address must be proven first", async () => {
            mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", emailConfirmed: false }));
            renderPage(<Host target={{ kind: "files" }} />);

            const strip = within(await findStrip());
            expect(strip.getByRole("link", { name: "Підтвердити пошту" })).toHaveAttribute("href", "/profile");
        });

        it("says that the number is missing, who enters it, and offers no copy at all", async () => {
            mockApi("get", "/api/v1/profile", makeProfile());
            mockApi("get", "/api/v1/signing/files/limits", json(limits()));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            const strip = within(await findStrip());
            expect(strip.getByText("Не вказано")).toBeInTheDocument();
            expect(strip.getByText(/Попросіть адміністратора внести номер/)).toBeInTheDocument();
            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByRole("combobox", { name: "Алгоритм підпису" })).toBeInTheDocument();
            expect(screen.queryByRole("checkbox", { name: /Зберегти копію в кабінеті/ })).not.toBeInTheDocument();
        });

        it("sends an administrator who enters their own number to the profile", async () => {
            mockApi("get", "/api/v1/profile", makeProfile({ canEditTaxNumber: true }));
            renderPage(<Host target={{ kind: "files" }} />);

            const strip = within(await findStrip());
            expect(strip.getByRole("link", { name: "Вказати РНОКПП" })).toHaveAttribute("href", "/profile");
        });
    });

    describe("a document", () => {
        beforeEach(() => {
            // The number of the signer is bound already unless a test says otherwise.
            mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
            viewed.length = 0;
        });

        it("lets the signer read the checked file, without another download, also while someone else signs", async () => {
            const { opened, open } = gate();
            const downloads = mockApi("get", "/api/v1/documents/{id}/file", async () => {
                await opened;
                return file("order.pdf", documentText);
            });
            mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(409, "signing_turn", "Зараз підписує інший підписант."),
            );
            const { user } = renderPage(<Host target={await documentTarget()} />);
            // Nothing to read before the checksum was compared.
            expect(screen.getByRole("button", { name: "Переглянути" })).toBeDisabled();

            open();
            await waitFor(() => expect(screen.getByRole("button", { name: "Переглянути" })).toBeEnabled());
            await user.click(screen.getByRole("button", { name: "Переглянути" }));

            const window = within((await screen.findByRole("heading", { name: "order.pdf" })).closest("dialog") as HTMLElement);
            await waitFor(() => expect(viewed.map((bytes) => new TextDecoder().decode(bytes))).toEqual([documentText]));
            expect(window.getByRole("link", { name: "Завантажити" })).toHaveAttribute("href", "/api/v1/documents/d1/file");
            expect(downloads).toHaveLength(1);
            await user.click(window.getByRole("button", { name: "Закрити" }));
            await waitFor(() => expect(screen.queryByRole("heading", { name: "order.pdf" })).not.toBeInTheDocument());
        });

        it("shows nothing of a file with another checksum, and offers only the download of a format the cabinet does not show", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7 інший"));
            const target = await documentTarget();
            const view = renderPage(<Host target={target} />);
            expect(await screen.findByText(/Контрольна сума файлу не збігається/)).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Переглянути" })).toBeDisabled();
            view.unmount();

            renderPage(<Host target={{ ...target, isPdf: false } as SigningTarget} />);
            expect(await screen.findByText(/Контрольна сума файлу не збігається/)).toBeInTheDocument();
            expect(screen.queryByRole("button", { name: "Переглянути" })).not.toBeInTheDocument();
            expect(screen.getByText("Перегляд цього формату недоступний — завантажте файл")).toBeInTheDocument();
            expect(screen.getByRole("link", { name: "Завантажити" })).toHaveAttribute("href", "/api/v1/documents/d1/file");
        });

        it("shows a text file that is signed", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.txt", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(409, "signing_turn", "Зараз підписує інший підписант."),
            );
            const target = await documentTarget();
            const { user } = renderPage(<Host target={{ ...target, fileName: "order.txt", isPdf: false } as SigningTarget} />);
            const view = await screen.findByRole("button", { name: "Переглянути" });
            await waitFor(() => expect(view).toBeEnabled());

            await user.click(view);

            expect(await screen.findByText(documentText)).toBeInTheDocument();
        });

        it("binds the РНОКПП with the read key before the first signature, then signs (review R2-V01)", async () => {
            const statement =
                "Заява про підтвердження РНОКПП\n\nКабінет: Кабінет організаційних документів (ODC), https://odc.example\n" +
                "Я підтверджую, що РНОКПП 1234567899 належить мені.\nОбліковий запис: owner@example.com\n";
            const challenges = mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                data: statementData(statement),
                expiresAt: "2026-12-01T10:10:00Z",
            });
            let commandsAtConfirmation: string[] = [];
            const confirmations = mockApi("post", "/api/v1/signing/tax-number/confirmation", () => {
                commandsAtConfirmation = signingCommands();
                return new Response(null, { status: 204 });
            });
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            // Nothing is asked before the person signs.
            expect(challenges).toHaveLength(0);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            // Review R2-W02: the statement is shown whole, exactly as it is signed, and nothing is signed until the person
            // ticked that they read it and pressed «Підписати заяву».
            const dialog = within(await statementDialog());
            expect(dialog.getByRole("button", { name: "Підписати заяву" })).toBeDisabled();
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(0);
            expect(await signStatement(user)).toBe(statement);

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            // The statement first, as an enveloped CAdES signature, then the document.
            const signs = signing.calls.filter((call) => call.command === "sign");
            expect(signs).toEqual([
                expect.objectContaining({
                    format: "CAdES",
                    packaging: "Enveloped",
                    level: "BES",
                    algorithm: "DSTU7564",
                    files: [{ name: "odc-tax-number-confirmation.txt", text: statement }],
                    previous: null,
                }),
                expect.objectContaining({
                    format: "CAdES",
                    packaging: "Detached",
                    level: "XL-CSK",
                    files: [{ name: "order.pdf", text: documentText }],
                }),
            ]);
            expect(confirmations[0]?.body).toEqual({ challenge: "token-1", signature: "MIIB" });
            expect(confirmations[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
            // The confirmation was sent before the document was signed, and the key was still there.
            expect(commandsAtConfirmation.filter((command) => command === "sign")).toHaveLength(1);
            expect(commandsAtConfirmation).not.toContain("reset");
            expect(uploads).toHaveLength(1);
        });

        it("signs nothing more when the server refuses the confirmation and says why", async () => {
            mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                data: btoa("statement"),
                expiresAt: "2026-12-01T10:10:00Z",
            });
            mockApi(
                "post",
                "/api/v1/signing/tax-number/confirmation",
                problem(409, "tax_number_taken", "Ваш РНОКПП уже підтверджено підписом в іншому обліковому записі кабінету."),
            );
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            await signStatement(user);

            expect(
                await screen.findByText("Ваш РНОКПП уже підтверджено підписом в іншому обліковому записі кабінету."),
            ).toBeInTheDocument();
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(1);
            expect(uploads).toHaveLength(0);
            expect(screen.queryByText("Документ підписано")).not.toBeInTheDocument();
        });

        it("points to the profile when the address is not proven, and signs nothing (review R2-Y01)", async () => {
            mockApi(
                "post",
                "/api/v1/signing/tax-number/challenge",
                problem(409, "email_unconfirmed", "Спершу підтвердьте свою адресу електронної пошти в профілі."),
            );
            const confirmations = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            // The page still shows the state it read before the address was changed elsewhere.
            let emailConfirmed = true;
            mockApi("get", "/api/v1/profile", () => json(makeProfile({ taxNumber: "1234567899", emailConfirmed })));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            emailConfirmed = false;
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            // The refusal reads the state again: the strip above the steps now leads to the profile.
            expect(await screen.findByRole("link", { name: "Підтвердити пошту" })).toHaveAttribute("href", "/profile");
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(0);
            expect(confirmations).toHaveLength(0);
            expect(uploads).toHaveLength(0);
        });

        it("signs nothing when the person declines the statement (review R2-W02)", async () => {
            mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                data: statementData("Заява про підтвердження РНОКПП\n"),
                expiresAt: "2026-12-01T10:10:00Z",
            });
            const confirmations = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            await user.click(within(await statementDialog()).getByRole("button", { name: "Скасувати" }));

            expect(await screen.findByText("Ви не підписали заяву про РНОКПП, тому документ не підписано.")).toBeInTheDocument();
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(0);
            expect(confirmations).toHaveLength(0);
            expect(uploads).toHaveLength(0);
            expect(screen.queryByRole("heading", { name: "Підписати заяву про РНОКПП?" })).not.toBeInTheDocument();
            expect(screen.queryByText("Документ підписано")).not.toBeInTheDocument();
        });

        it("refuses a statement it cannot show exactly as it would be signed", async () => {
            mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                // Not UTF-8: no text shows these bytes.
                data: btoa("\xff\xfe statement"),
                expiresAt: "2026-12-01T10:10:00Z",
            });
            const confirmations = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(
                await screen.findByText("Заяву про РНОКПП не вдалося показати саме такою, якою її буде підписано, тому її не підписано."),
            ).toBeInTheDocument();
            expect(screen.queryByRole("heading", { name: "Підписати заяву про РНОКПП?" })).not.toBeInTheDocument();
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(0);
            expect(confirmations).toHaveLength(0);
            expect(uploads).toHaveLength(0);
        });

        it("shows every signer of the signed version as Дія does, and the protocol", async () => {
            signing.verifyResult = {
                format: "PAdES",
                container: "order.pdf",
                packaging: null,
                content: null,
                signatures: [
                    {
                        signer: { ...makeKeyOwner(), country: "UA" },
                        time: "2026-12-01T10:00:05Z",
                        isTimeStamp: true,
                        isSignatureTimeStamp: true,
                        isClaimed: false,
                        level: "B-LT",
                        keyType: "DSTU4145",
                        qualified: true,
                        qscd: false,
                        stamp: false,
                    },
                ],
            };
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({ profile: { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: false } }),
            );
            mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            // The worker read the signed file back with the library, after the key was released.
            const commands = signingCommands();
            expect(commands.lastIndexOf("verify")).toBeGreaterThan(commands.indexOf("reset"));
            const sheet = within(await screen.findByRole("region", { name: "Підпис у файлі" }));
            // The key they signed with marks their own signature.
            expect(sheet.getByText("Ваш підпис")).toBeInTheDocument();
            // The outcome alone is announced, never the sheet, which is searched and paged.
            expect(screen.getByText("Документ підписано").closest("[role=status]")).not.toContainElement(sheet.getByText("Ваш підпис"));
            expect(screen.getByText("Україна")).toBeInTheDocument();
            expect(
                screen.getByText("Час підпису (підтверджено кваліфікованою позначкою часу для підпису від Надавача)"),
            ).toBeInTheDocument();
            expect(screen.getByText("ДСТУ 4145")).toBeInTheDocument();
            // A qualified certificate with a key in a file: an advanced signature, as Дія calls it.
            expect(screen.getByText("Удосконалений")).toBeInTheDocument();
            expect(screen.getByText("Кваліфікований")).toBeInTheDocument();
            expect(screen.getByText("Підписаний PDF-файл (PAdES)")).toBeInTheDocument();
            expect(screen.getByText("З повними даними для перевірки (PAdES-B-LT)")).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Завантажити протокол order_Validation_Report.pdf" })).toBeInTheDocument();
        });

        it("signs with the format, packaging and level the author chose for the route and the algorithm the signer chooses", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({ profile: { format: "AsicE", packaging: "Enveloped", level: "B-LTA", international: false } }),
            );
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            // What the author chose is told in one line, folded: the signer has nothing to decide but the algorithm.
            expect(panel("Параметри підпису")).not.toHaveAttribute("open");
            expect(panel("Параметри підпису")).toHaveTextContent("XAdES-B-LTA · ДСТУ 4145 з ДСТУ 7564");
            await user.click(screen.getByText("Параметри підпису"));
            expect(screen.getByText("ASiC-E")).toBeVisible();
            // The level names the signature inside the container.
            expect(screen.getByText("XAdES")).toBeInTheDocument();
            expect(screen.getByText("XAdES-B-LTA")).toBeInTheDocument();
            // The route does not fix the algorithm: the signer chooses it before the key is read.
            expect(await optionsOf(user, "Алгоритм підпису")).toEqual(["ДСТУ 4145 з ДСТУ 7564", "ДСТУ 4145 з ГОСТ 34.311"]);
            expect(screen.getByRole("combobox", { name: "Алгоритм підпису" })).toHaveTextContent("ДСТУ 4145 з ДСТУ 7564");
            await chooseOption(user, "Алгоритм підпису", "ДСТУ 4145 з ГОСТ 34.311");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "AsicE", packaging: "Enveloped", level: "B-LTA", algorithm: "GOST34311" });
            const form = uploads[0]?.body as FormData;
            expect(form.get("format")).toBe("AsicE");
            expect(form.get("level")).toBe("B-LTA");
            // The algorithm never goes to the server.
            expect(form.get("algorithm")).toBeNull();
        });

        it("stops before signing for recipients in the EU when the key has only a national algorithm", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const profile = { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: true } as const;
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession({ profile }));
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const national = makeKeyCertificates();
            signing.owner = { ...makeKeyOwner(), certificates: national };
            const { user } = renderPage(<Host target={await documentTarget()} />);
            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(panel("Параметри підпису")).toHaveTextContent("PAdES-B-LT · ECDSA або RSA");
            // The hash of a national key is nothing to choose here.
            expect(screen.queryByRole("combobox", { name: "Алгоритм підпису" })).not.toBeInTheDocument();

            await readKey(user);
            expect(screen.getByText("Цей ключ не підходить для отримувачів у ЄС")).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
            expect(signingCommands()).not.toContain("sign");

            // A key that also holds an ECDSA certificate signs, and with that one alone.
            const suitable = national.map((item) => ({ ...item, keyType: "ECDSA" as const, serial: `EC${item.serial}` }));
            signing.owner = { ...makeKeyOwner(), certificates: [...national, ...suitable] };
            await user.click(screen.getByRole("button", { name: "Інший ключ" }));
            await readKey(user);
            expect(screen.queryByText("Цей ключ не підходить для отримувачів у ЄС")).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "PAdES", level: "B-LT", international: true });
            expect(uploads).toHaveLength(1);
        });

        it("checks the file, takes the turn, reads the key and uploads the signature, all in one step", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            let commandsAtUpload: string[] = [];
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", () => {
                commandsAtUpload = signingCommands();
                return json({});
            });
            const onSigned = vi.fn();
            const { user } = renderPage(<Host target={await documentTarget()} onSigned={onSigned} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(screen.queryByText(/Ваш підпис буде додано до наявних/)).not.toBeInTheDocument();

            // One step: nothing to go through, and no key was read yet.
            expect(screen.queryByRole("button", { name: "Далі" })).not.toBeInTheDocument();
            expect(screen.queryByText(/Крок 1 з/)).not.toBeInTheDocument();
            expect(signingCommands()).not.toContain("readKey");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(onSigned).toHaveBeenCalledOnce();
            expect(signing.calls).toContainEqual({
                command: "readKey",
                fileName: "Key-6.dat",
                password: "secret",
                provider: -1,
                certificates: 0,
            });
            expect(signCall()).toEqual({
                command: "sign",
                format: "CAdES",
                packaging: "Detached",
                level: "XL-CSK",
                algorithm: "DSTU7564",
                files: [{ name: "order.pdf", text: documentText }],
                previous: null,
            });

            // The turn was taken when the panel opened and renewed right before signing.
            expect(sessions).toHaveLength(2);
            const upload = uploads[0];
            expect(upload?.path).toBe("/api/v1/documents/d1/signatures");
            expect(upload?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
            const form = upload?.body as FormData;
            expect(form.get("format")).toBe("CAdES");
            expect(form.get("packaging")).toBe("Detached");
            expect(form.get("level")).toBe("XL-CSK");
            expect(form.get("keyMedia")).toBe("File");
            expect((form.get("signature") as File).name).toBe("order.pdf.p7s");
            expect(form.get("baseSignatureId")).toBeNull();

            // The key goes away right after signing, before the signature is uploaded.
            expect(commandsAtUpload.slice(commandsAtUpload.indexOf("sign"))).toContain("reset");
        });

        it("refuses a file whose checksum is not the registered one and takes no turn", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7 змінений"));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            renderPage(<Host target={await documentTarget()} />);

            expect(
                await screen.findByText(
                    "Контрольна сума файлу не збігається із зареєстрованою, тому підписати його не можна. Повідомте адміністратора.",
                ),
            ).toBeInTheDocument();
            expectNoKeyForm();
            expect(screen.queryByText("Цілісність підтверджено")).not.toBeInTheDocument();
            expect(sessions).toHaveLength(0);
        });

        it("toasts a file that could not be loaded and loads it again on request", async () => {
            let broken = true;
            mockApi("get", "/api/v1/documents/{id}/file", () =>
                broken ? new Response(null, { status: 500 }) : file("order.pdf", documentText),
            );
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Не вдалося завантажити файл документа. Спробуйте ще раз.")).toBeInTheDocument();
            expectNoKeyForm();
            expect(sessions).toHaveLength(0);

            broken = false;
            await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));
            expect(await screen.findByText("Оберіть файл ключа")).toBeInTheDocument();
            expect(screen.queryByRole("button", { name: "Спробувати ще раз" })).not.toBeInTheDocument();
            expect(sessions).toHaveLength(1);
        });

        it("asks for the key only after the file is checked and the turn is taken", async () => {
            const loading = gate();
            const turn = gate();
            mockApi("get", "/api/v1/documents/{id}/file", async () => {
                await loading.opened;
                return file("order.pdf", documentText);
            });
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", async () => {
                await turn.opened;
                return json(makeSession());
            });
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Перевіряємо, що файл не змінювався після реєстрації.")).toBeInTheDocument();
            expectNoKeyForm();
            expect(sessions).toHaveLength(0);

            // The checked file alone is not enough: another signer may hold the turn.
            loading.open();
            await waitFor(() => expect(sessions).toHaveLength(1));
            expectNoKeyForm();
            expect(screen.queryByText("Параметри підпису")).not.toBeInTheDocument();

            turn.open();
            expect(await screen.findByText("Оберіть файл ключа")).toBeInTheDocument();
            expect(screen.getByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(panel("Параметри підпису")).toBeInTheDocument();
            // The key is not read yet, so nothing can be signed.
            expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
        });

        it("takes no turn when the window was closed while the file was loading", async () => {
            const loading = gate();
            const files = mockApi("get", "/api/v1/documents/{id}/file", async () => {
                await loading.opened;
                return file("order.pdf", documentText);
            });
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const { user } = renderPage(<Host target={await documentTarget()} />);

            await waitFor(() => expect(files).toHaveLength(1));
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));
            loading.open();

            // Time enough for the answer to arrive and be checked.
            await new Promise((resolve) => setTimeout(resolve, 100));
            expect(sessions).toHaveLength(0);
        });

        it("gives up a turn granted after the window was closed", async () => {
            const turn = gate();
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", async () => {
                await turn.opened;
                return json(makeSession());
            });
            const released = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
            const { user } = renderPage(<Host target={await documentTarget()} />);

            await waitFor(() => expect(sessions).toHaveLength(1));
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));
            expect(released).toHaveLength(0);
            turn.open();

            await waitFor(() => expect(released).toHaveLength(1));
            expect(screen.queryByText("Оберіть файл ключа")).not.toBeInTheDocument();
        });

        it("waits while another signer holds the turn", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(409, "signing_turn", "Документ зараз підписує інша особа."),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Зачекайте своєї черги")).toBeInTheDocument();
            expect(screen.getByText("Документ зараз підписує інша особа.")).toBeInTheDocument();
            expectNoKeyForm();
        });

        it("says in the window that an account without a taxpayer number cannot sign, before any key is read", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(403, "tax_number_required", "У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна."),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна.")).toBeInTheDocument();
            expect(screen.queryByText("Цілісність підтверджено")).not.toBeInTheDocument();
            expect(sessions).toHaveLength(1);
            expectNoKeyForm();
            expect(signingCommands()).not.toContain("readKey");
        });

        it("puts the seal of the organization and binds nobody's taxpayer number", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession({ seal: { name: "Ліцей № 1", code: "00032112" } }));
            const challenges = mockApi("post", "/api/v1/signing/tax-number/challenge", json({}));
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={{ ...(await documentTarget()), seal: true } as SigningTarget} />);

            expect(await screen.findByText("Печатка організації «Ліцей № 1»")).toBeInTheDocument();
            await screen.findByText("Оберіть файл ключа");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Накласти печатку" }));

            expect(await screen.findByText("Печатку накладено")).toBeInTheDocument();
            expect(uploads).toHaveLength(1);
            expect(challenges).toHaveLength(0);
        });

        it("asks for no key when the route wants a signature where the window was opened for the seal", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            renderPage(<Host target={{ ...(await documentTarget()), seal: true } as SigningTarget} />);

            expect(await screen.findByText(/Маршрут документа змінився/)).toBeInTheDocument();
            expect(screen.queryByText("Оберіть файл ключа")).not.toBeInTheDocument();
        });

        it("says before any key is read that the organization has no code", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(409, "organization_code_required", "Для організації не вказано код ЄДРПОУ."),
            );
            renderPage(<Host target={{ ...(await documentTarget()), seal: true } as SigningTarget} />);

            expect(await screen.findByText("Для організації не вказано код ЄДРПОУ.")).toBeInTheDocument();
            expect(screen.queryByText("Оберіть файл ключа")).not.toBeInTheDocument();
        });

        it("adds the signature to the newest signed version after checking its checksum", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", signedText));
            const session = makeSession({
                baseSignatureId: "s1",
                baseSha256: (await hashOf(signedText)).toUpperCase(),
                profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK", international: false },
                signatureCount: 1,
            });
            mockApi("post", "/api/v1/documents/{id}/signing-session", session);
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Ваш підпис буде додано до наявних: 1")).toBeInTheDocument();
            expect(
                screen.getByText(
                    "Параметри підпису задав автор маршруту: підписи всіх підписантів збираються в одному файлі. Алгоритм підпису оберіть самі.",
                ),
            ).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "CAdES", packaging: "Enveloped", previous: { text: signedText, signatures: 1 } });
            expect((uploads[0]?.body as FormData).get("baseSignatureId")).toBe("s1");
        });

        it("signs the document itself on an ASiC-S route: its signatures stay apart, nothing is appended", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({
                    profile: { format: "AsicS", packaging: "Enveloped", level: "XL-CSK", international: false },
                    signatureCount: 0,
                }),
            );
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(screen.queryByText(/Ваш підпис буде додано до наявних/)).not.toBeInTheDocument();
            expect(
                screen.getByText(
                    "Параметри підпису задав автор маршруту: кожен підписант підписує документ окремим файлом підпису. Алгоритм підпису оберіть самі.",
                ),
            ).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "AsicS", packaging: "Enveloped", level: "XL-CSK", previous: null });
            expect((uploads[0]?.body as FormData).get("baseSignatureId")).toBeNull();
        });

        it("refuses a signed version changed after signing", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", "змінено"));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({
                    baseSignatureId: "s1",
                    baseSha256: await hashOf(signedText),
                    profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK", international: false },
                    signatureCount: 1,
                }),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(
                await screen.findByText(
                    "Останню підписану версію змінено після підписання: її контрольна сума не збігається із зареєстрованою, тому підписати її не можна. Повідомте адміністратора.",
                ),
            ).toBeInTheDocument();
            expectNoKeyForm();
        });

        it("releases the key and signs nothing when the version another signer left cannot be signed", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", "змінено"));
            const later = makeSession({ baseSignatureId: "s2", baseSha256: await hashOf(signedText), signatureCount: 1 });
            let granted = 0;
            mockApi("post", "/api/v1/documents/{id}/signing-session", () => json(granted++ === 0 ? makeSession() : later));
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText(/^Останню підписану версію змінено після підписання/)).toBeInTheDocument();
            expect(signingCommands().at(-1)).toBe("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
            await waitFor(() => expectNoKeyForm());
            expect(signingCommands()).not.toContain("sign");
            expect(uploads).toHaveLength(0);
        });

        it("loads the newest version again when another signer signed meanwhile and does not sign", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", signedText));
            const later = makeSession({
                baseSignatureId: "s2",
                baseSha256: await hashOf(signedText),
                profile: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
                signatureCount: 1,
            });
            let granted = 0;
            mockApi("post", "/api/v1/documents/{id}/signing-session", () => json(granted++ === 0 ? makeSession() : later));
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(
                await screen.findByText(
                    "Поки Ви підписували, документ підписав інший підписант. Завантажено останню версію — натисніть «Підписати» ще раз.",
                ),
            ).toBeInTheDocument();
            expect(signingCommands()).not.toContain("sign");
            expect(uploads).toHaveLength(0);
        });

        it("keeps the owner's card while the signature is sent, and asks for the key again only after a refusal", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            let refuse: () => void = () => undefined;
            const held = new Promise<void>((resolve) => {
                refuse = resolve;
            });
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", async () => {
                await held;
                return problem(400, "certificate_other_person", "Сертифікат видано іншій особі.");
            });
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            // The key itself is released already: only its owner stays on the screen.
            await waitFor(() => expect(uploads).toHaveLength(1));
            expect(signingCommands().at(-1)).toBe("reset");
            expect(screen.getByText("Шевченко Тарас Григорович")).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Інший ключ" })).toBeDisabled();
            expect(screen.queryByText("Оберіть файл ключа")).not.toBeInTheDocument();

            refuse();
            expect(await screen.findByText("Оберіть файл ключа")).toBeInTheDocument();
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
        });

        it("toasts a signature the server refuses and stays on the step", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            mockApi("post", "/api/v1/documents/{id}/signatures", () =>
                problem(400, "certificate_other_person", "Сертифікат видано іншій особі."),
            );
            const onSigned = vi.fn();
            const { user } = renderPage(<Host target={await documentTarget()} onSigned={onSigned} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Сертифікат видано іншій особі.")).toBeInTheDocument();
            expect(screen.queryByText("Документ підписано")).not.toBeInTheDocument();
            expect(onSigned).not.toHaveBeenCalled();
        });

        it("releases the key and gives up the turn when the window closes", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const released = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
            const { user } = renderPage(<Host target={await documentTarget("d-closed")} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            const before = signing.calls.length;
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));

            await waitFor(() =>
                expect(released.filter((call) => call.path === "/api/v1/documents/d-closed/signing-session")).toHaveLength(1),
            );
            expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
        });

        it("releases the key and gives up the turn when the page is left", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const released = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
            const { user, unmount } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            const before = signing.calls.length;
            unmount();

            await waitFor(() => expect(released).toHaveLength(1));
            expect(signing.calls.slice(before).map((call) => call.command)).toEqual(["reset", "dispose"]);
        });

        it("releases the key when the browser hides the page, and takes the turn again when it comes back", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const released = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            const before = signing.calls.length;
            fireEvent(window, new Event("pagehide"));

            await waitFor(() => expect(released).toHaveLength(1));
            expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
            expectNoKeyForm();

            // The "back" button of the browser shows the kept page: the turn is asked for again, and so is the key.
            fireEvent(window, Object.assign(new Event("pageshow"), { persisted: true }));
            expect(await screen.findByText("Оберіть файл ключа")).toBeInTheDocument();
            expect(sessions).toHaveLength(2);
        });

        it("signs nothing when the window goes away while the turn is being renewed", async () => {
            const renewal = gate();
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            let granted = 0;
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", async () => {
                if (granted++ > 0) {
                    await renewal.opened;
                }

                return json(makeSession());
            });
            const released = mockApi("delete", "/api/v1/documents/{id}/signing-session", 204);
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            await waitFor(() => expect(sessions).toHaveLength(2));
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));
            await waitFor(() => expect(released).toHaveLength(1));
            renewal.open();

            // The renewed turn is given up too.
            await waitFor(() => expect(released).toHaveLength(2));
            expect(signingCommands()).not.toContain("sign");
        });
    });

    describe("local files", () => {
        beforeEach(() => {
            // A copy in the cabinet needs the bound number: bound already unless a test says otherwise.
            mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
        });

        it("adds files to the chosen ones and takes them off, keeping the focus in the list", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);
            const first = new File(["перший"], "a.txt", { lastModified: 1 });

            pick("Перетягніть файли або натисніть, щоб обрати", first);
            pick("Додати ще файли", new File(["другий"], "b.txt"));
            expect(screen.getByRole("button", { name: "Прибрати a.txt" })).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Прибрати b.txt" })).toBeInTheDocument();

            // The very same file again changes nothing and needs no words.
            pick("Додати ще файли", first);
            expect(screen.getAllByRole("button", { name: /^Прибрати / })).toHaveLength(2);
            expect(screen.queryByText("Файл із такою назвою вже додано")).not.toBeInTheDocument();

            // Another file of that name could not be told from it in the signature.
            pick("Додати ще файли", new File(["інакше"], "a.txt", { lastModified: 2 }));
            expect(await screen.findByText("Файл із такою назвою вже додано")).toBeInTheDocument();
            expect(screen.getAllByRole("button", { name: /^Прибрати / })).toHaveLength(2);

            await user.click(screen.getByRole("button", { name: "Прибрати a.txt" }));
            expect(screen.queryByRole("button", { name: "Прибрати a.txt" })).not.toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Прибрати b.txt" })).toHaveFocus();

            await user.click(screen.getByRole("button", { name: "Прибрати b.txt" }));
            expect(screen.queryByRole("button", { name: /^Прибрати / })).not.toBeInTheDocument();
            expect(document.querySelector("input[type=file]")).toHaveFocus();
            expect(screen.getByText("Перетягніть файли або натисніть, щоб обрати")).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Далі" })).toBeDisabled();
        });

        it("signs every file added in turn", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["перший"], "a.txt"));
            pick("Додати ще файли", new File(["другий"], "b.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall().files).toEqual([
                { name: "a.txt", text: "перший" },
                { name: "b.txt", text: "другий" },
            ]);
        });

        it("releases the key when the person goes back from its step", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            const before = signing.calls.length;
            await user.click(screen.getByRole("button", { name: "Назад" }));

            expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
        });

        it("releases a key nobody uses (review R6-E06)", async () => {
            // The clock runs by itself, and the test moves it on once the key is read.
            vi.useFakeTimers({ shouldAdvanceTime: true });
            try {
                const { user } = renderPage(<Host target={{ kind: "files" }} />);
                pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
                await user.click(screen.getByRole("button", { name: "Далі" }));
                await user.click(screen.getByRole("button", { name: "Далі" }));
                await readKey(user);
                const before = signing.calls.length;
                act(() => {
                    vi.advanceTimersByTime(keyIdleLimit);
                });

                expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
                expect(screen.getByText("Оберіть файл ключа")).toBeInTheDocument();
                expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
            } finally {
                vi.useRealTimers();
            }
        });

        it("releases the key given up for another one and asks for a key again", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            const before = signing.calls.length;
            await user.click(screen.getByRole("button", { name: "Інший ключ" }));

            expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
            expect(screen.getByText("Оберіть файл ключа")).toBeInTheDocument();
        });

        it("releases a key still being read when the window closes, at once and when it was read", async () => {
            let finish: (owner: KeyOwner) => void = () => undefined;
            const reading = vi.spyOn(FakeSigningClient.prototype, "readKey").mockImplementation(
                () =>
                    new Promise<KeyOwner>((resolve) => {
                        finish = resolve;
                    }),
            );
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
            await user.type(screen.getByLabelText("Пароль ключа"), "secret");
            await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
            await waitFor(() => expect(reading).toHaveBeenCalledOnce());
            const resets = () => signingCommands().filter((command) => command === "reset").length;
            const before = resets();
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));
            await waitFor(() => expect(resets()).toBeGreaterThan(before));

            const closed = resets();
            finish(makeKeyOwner());
            await waitFor(() => expect(resets()).toBeGreaterThan(closed));
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
            reading.mockRestore();
        });

        it("signs on the device and uploads nothing unless the user keeps a copy", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ })).not.toBeChecked();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByText("Не зберігати")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            // No request reached the server (an unmocked one would fail the test): neither the limits nor the files.
            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(screen.getByText("Підписаний файл є лише на цьому пристрої: завантажте його.")).toBeInTheDocument();
            expect(signCall().files).toEqual([{ name: "note.txt", text: "текст" }]);
            expect(signingCommands().slice(signingCommands().indexOf("sign"))).toContain("reset");
            expect(screen.getByRole("button", { name: "Завантажити підписаний файл" })).toBeInTheDocument();
        });

        it("signs the picked files on the device, keeps the signature with its file in the cabinet and offers it", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits()));
            let commandsAtUpload: string[] = [];
            const saved = mockApi("post", "/api/v1/signing/files", () => {
                commandsAtUpload = signingCommands();
                return json({ id: "f1" }, 201);
            });
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            expect(await screen.findByText("note.txt", { selector: "span" })).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(await screen.findByText("Зберегти після перевірки сервером")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            // Signed in the recommended format unless the user chose otherwise: ASiC-E with XAdES-B-LT inside.
            expect(signCall()).toEqual({
                command: "sign",
                format: "AsicE",
                packaging: "Enveloped",
                level: "B-LT",
                algorithm: "DSTU7564",
                files: [{ name: "note.txt", text: "текст" }],
                previous: null,
            });
            await waitFor(() => expect(saved).toHaveLength(1));
            const form = saved[0]?.body as FormData;
            expect(form.get("format")).toBe("AsicE");
            expect(form.get("packaging")).toBe("Enveloped");
            expect(form.get("level")).toBe("B-LT");
            expect(form.get("algorithm")).toBeNull();
            expect((form.get("signature") as File).name).toBe("note.asice");
            const kept = form.getAll("files") as File[];
            expect(kept.map((file) => file.name)).toEqual(["note.txt"]);
            expect(await kept[0]?.text()).toBe("текст");
            expect(await screen.findByText("Збережено в розділі «Мої підписані файли» нижче.")).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Підписати інші файли" })).toBeInTheDocument();

            // The key was released before the upload began.
            expect(commandsAtUpload.slice(commandsAtUpload.indexOf("sign"))).toContain("reset");
        });

        it("keeps a copy only after binding the РНОКПП, and otherwise signs, sends no copy and says why", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits()));
            mockApi(
                "post",
                "/api/v1/signing/tax-number/challenge",
                // Made anew for each request: happy-dom loses the body of an answer cloned twice (here and by the step-up).
                () => problem(403, "tax_number_required", "У Вашому обліковому записі не вказано РНОКПП."),
            );
            const kept = mockApi("post", "/api/v1/signing/files", json({}));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            // The file is signed all the same; no copy is sent, and the result gives the confirmation's own reason.
            expect(await screen.findByText("Файл не збережено в кабінеті")).toBeInTheDocument();
            expect(screen.getByText(/У Вашому обліковому записі не вказано РНОКПП./)).toBeInTheDocument();
            expect(signing.calls.filter((call) => call.command === "sign")).toHaveLength(1);
            expect(kept).toHaveLength(0);
            expect(screen.getByRole("button", { name: "Завантажити підписаний файл" })).toBeInTheDocument();
        });

        it("signs the files but keeps no copy when the person declines the statement (review R2-W02)", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits()));
            mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                data: statementData("Заява про підтвердження РНОКПП\n"),
                expiresAt: "2026-12-01T10:10:00Z",
            });
            const confirmations = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
            const kept = mockApi("post", "/api/v1/signing/files", json({}));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            await user.click(within(await statementDialog()).getByRole("button", { name: "Скасувати" }));

            // Only the files were signed: the statement never reached the key and no copy was sent.
            expect(await screen.findByText("Файл не збережено в кабінеті")).toBeInTheDocument();
            expect(screen.getByText(/Ви не підписали заяву про РНОКПП\./)).toBeInTheDocument();
            expect(signing.calls.filter((call) => call.command === "sign")).toEqual([
                expect.objectContaining({ files: [{ name: "note.txt", text: "текст" }] }),
            ]);
            expect(confirmations).toHaveLength(0);
            expect(kept).toHaveLength(0);
        });

        it("offers every format, type, level and algorithm, recommends ASiC-E and signs with the chosen ones", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["%PDF-1.7"], "order.pdf"));
            await user.click(screen.getByRole("button", { name: "Далі" }));

            // A drop-down, as in Дія: ASiC-E chosen first and marked recommended, with Дія's advice under it.
            expect(await formatsOffered(user)).toEqual(["XAdES", "PAdES", "CAdES", "ASiC-E", "ASiC-S"]);
            expectFormat("ASiC-E");
            const offered = await optionsOf(user, formatChoice);
            expect(offered).toContain("ASiC-E. Дані та підпис зберігаються в архіві (розширений формат) (рекомендовано)");
            expect(offered).toContain("PAdES. Дані та підпис зберігаються в PDF-файлі (*.pdf)");
            expect(screen.getByText(/Рекомендуємо підписувати документи у форматі ASiC-E/)).toBeInTheDocument();

            // The rest is folded, and what it holds is told in its line: the defaults suit most files.
            expect(panel("Додаткові параметри")).not.toHaveAttribute("open");
            expect(within(panel("Додаткові параметри")).getByText("XAdES-B-LT · ДСТУ 4145 з ДСТУ 7564")).toBeInTheDocument();
            await user.click(screen.getByText("Додаткові параметри"));
            expect(screen.getByRole("combobox", { name: "Алгоритм підпису" })).toBeVisible();
            expect(await optionsOf(user, "Алгоритм підпису")).toEqual(["ДСТУ 4145 з ДСТУ 7564", "ДСТУ 4145 з ГОСТ 34.311"]);

            // ASiC-E holds XAdES unless the user chooses CAdES, which switches the levels.
            expect(await optionsOf(user, "Формат підпису в контейнері")).toEqual(["CAdES", "XAdES"]);
            expect(screen.getByRole("combobox", { name: "Рівень підпису" })).toHaveTextContent(
                "XAdES-B-LT — додаються повні дані для перевірки",
            );
            await chooseOption(user, "Формат підпису в контейнері", "CAdES");
            expect(screen.getByRole("combobox", { name: "Рівень підпису" })).toHaveTextContent(
                "CAdES-X Long — довгостроковий, з повними даними надавача для перевірки",
            );

            // PAdES has no type; its levels are the baseline ones, highest first.
            await chooseFormat(user, "PAdES");
            expect(screen.queryByRole("combobox", { name: "Формат підпису в контейнері" })).not.toBeInTheDocument();
            expect(await optionsOf(user, "Рівень підпису")).toEqual([
                "PAdES-B-LTA — підпис для тривалого (архівного) зберігання",
                "PAdES-B-LT — додаються повні дані для перевірки",
                "PAdES-B-T — додається позначка часу",
                "PAdES-B-B — базова перевірка достовірності й цілісності даних",
            ]);

            await chooseFormat(user, "CAdES");
            expect(await optionsOf(user, "Розміщення підпису")).toEqual([
                "Підпис та дані в окремих файлах (detached)",
                "Підпис та дані в одному файлі (enveloped)",
            ]);
            await chooseOption(user, "Розміщення підпису", "Підпис та дані в одному файлі (enveloped)");
            await chooseOption(user, "Рівень підпису", "CAdES-T — додається позначка часу");
            await chooseOption(user, "Алгоритм підпису", "ДСТУ 4145 з ГОСТ 34.311");
            expect(screen.getByText("Підпис та дані в одному файлі (enveloped) · CAdES-T · ДСТУ 4145 з ГОСТ 34.311")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));

            // The summary of the next step (the fields of the previous one stay in the page, hidden).
            const summary = screen.getAllByRole("definition").map((item) => item.textContent);
            for (const value of ["CAdES", "Підпис та дані в одному файлі (enveloped)", "CAdES-T", "ДСТУ 4145 з ГОСТ 34.311"]) {
                expect(summary).toContain(value);
            }
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "CAdES", packaging: "Enveloped", level: "T", algorithm: "GOST34311" });
            expect(screen.getByText("order.pdf.p7s")).toBeInTheDocument();
        });

        it("signs one XML file with XAdES enveloped, the signature inside the document", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["<order/>"], "order.xml", { type: "application/xml" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await chooseFormat(user, "XAdES");
            expect(await optionsOf(user, "Розміщення підпису")).toEqual([
                "Підпис та дані в окремих файлах (detached)",
                "Підпис та дані в одному файлі (enveloped)",
            ]);
            await chooseOption(user, "Розміщення підпису", "Підпис та дані в одному файлі (enveloped)");
            expect(screen.queryByText(/оберіть файл XML/)).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "XAdES", packaging: "Enveloped", level: "B-LT" });
            expect(screen.getByText("order.xml.xml")).toBeInTheDocument();
        });

        it("refuses XAdES enveloped of a file that is no XML, as Дія does, and signs it detached once chosen", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt", { type: "text/plain" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await chooseFormat(user, "XAdES");
            expect(await optionsOf(user, "Розміщення підпису")).toEqual([
                "Підпис та дані в окремих файлах (detached)",
                "Підпис та дані в одному файлі (enveloped)",
            ]);
            await chooseOption(user, "Розміщення підпису", "Підпис та дані в одному файлі (enveloped)");
            expect(
                screen.getByText(
                    "За розміщення «Підпис та дані в одному файлі (enveloped)» підпис XAdES вкладається в сам документ XML. Оберіть файл XML або розміщення «Підпис та дані в окремих файлах (detached)».",
                ),
            ).toBeInTheDocument();
            // The step does not go on while the type cannot sign the file, and the settings that say why unfold.
            expect(panel("Додаткові параметри")).toHaveAttribute("open");
            expect(screen.getByRole("button", { name: "Далі" })).toBeDisabled();

            await chooseOption(user, "Розміщення підпису", "Підпис та дані в окремих файлах (detached)");
            expect(screen.queryByText(/оберіть файл XML/)).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "XAdES", packaging: "Detached" });
        });

        it("explains why a copy cannot be kept and then uploads nothing", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits({ usedBytes: 250 * 1024 * 1024 - 3 })));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            // Several files: XAdES or ASiC-E, both kept by the server, but the space is gone.
            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "a.txt"), new File(["інше"], "b.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(await formatsOffered(user)).toEqual(["XAdES", "ASiC-E"]);
            await chooseFormat(user, "XAdES");
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            expect(await screen.findByText(/Місця для Ваших підписаних файлів не вистачає/)).toBeInTheDocument();
            await chooseFormat(user, "ASiC-E");
            expect(await screen.findByText(/Місця для Ваших підписаних файлів не вистачає/)).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByText("Не зберігати")).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Підписаний файл є лише на цьому пристрої: завантажте його.")).toBeInTheDocument();
            expect(signCall().format).toBe("AsicE");
        });

        it("still offers the signed file when the cabinet refuses to keep it", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits()));
            mockApi("post", "/api/v1/signing/files", problem(400, "certificate_other_person", "Сертифікат видано іншій особі."));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл не збережено в кабінеті")).toBeInTheDocument();
            expect(screen.getByText(/Сертифікат видано іншій особі/)).toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Завантажити підписаний файл" })).toBeInTheDocument();
        });

        it("leaves out files over 25 MB, names them and keeps the rest", async () => {
            renderPage(<Host target={{ kind: "files" }} />);
            const large = new File(["x"], "big.bin");
            Object.defineProperty(large, "size", { value: 26 * 1024 * 1024 });

            pick("Перетягніть файли або натисніть, щоб обрати", large, new File(["текст"], "note.txt"));

            expect(await screen.findByText("Файли понад 25 МБ не додано: big.bin")).toBeInTheDocument();
            expect(screen.queryByText("big.bin")).not.toBeInTheDocument();
            expect(screen.getByRole("button", { name: "Прибрати note.txt" })).toBeInTheDocument();
        });

        it("shows the library's message when the key cannot be read", async () => {
            signing.readKeyFailure = new Error("Невірний пароль або пошкоджений ключ.");
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
            await user.type(screen.getByLabelText("Пароль ключа"), "wrong");
            await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

            expect(await screen.findByText("Невірний пароль або пошкоджений ключ.")).toBeInTheDocument();
            expect(screen.getByLabelText("Пароль ключа")).toHaveValue("");
        });

        it("toasts a library that does not load", async () => {
            signing.initFailure = new Error("");
            renderPage(<Host target={{ kind: "files" }} />);

            expect(await screen.findByText("Не вдалося завантажити бібліотеку підпису.")).toBeInTheDocument();
        });
    });
});
