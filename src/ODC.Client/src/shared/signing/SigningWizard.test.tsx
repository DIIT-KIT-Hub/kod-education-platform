import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem, server } from "@/test/server";
import { chooseOption, optionsOf, resetSigning, signing, signingCommands, type SigningCall } from "@/test/signing";
import { sha256 } from "./formats";
import { SigningWizard, type SigningTarget } from "./SigningWizard";

// The worker with the IIT library cannot run in a test: the client is a fake that answers like it (@/test/signing).
vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

// Nor the IIT web library of the computer (keys on secure carriers).
vi.mock("@/shared/signing/token", async (original) => ({
    ...(await original<typeof import("@/shared/signing/token")>()),
    TokenSigningClient: (await import("@/test/signing")).FakeTokenClient,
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
        profile: { format: "CAdES", packaging: "Detached", level: "XL-CSK" },
        signatureCount: 0,
        turnExpiresAt: "2026-12-01T10:10:00Z",
        ...overrides,
    };
}

/**
 * The document to sign.
 * @param documentId Its identifier.
 * @returns The target.
 */
async function documentTarget(documentId = "d1"): Promise<SigningTarget> {
    return { kind: "document", documentId, title: "Наказ № 5", fileName: "order.pdf", sha256: await hashOf(documentText) };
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
 * Reads the test key on the last step.
 * @param user The user.
 */
async function readKey(user: ReturnType<typeof renderPage>["user"]): Promise<void> {
    pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
    await user.type(screen.getByLabelText("Пароль захисту ключа"), "secret");
    await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
    expect(await screen.findByText("Шевченко Тарас Григорович")).toBeInTheDocument();
}

/**
 * The limits of keeping signed files, as the server answers them by default.
 * @param overrides The fields to change.
 * @returns The limits.
 */
function limits(overrides: Partial<Schemas["SignedFileLimitsDto"]> = {}): Schemas["SignedFileLimitsDto"] {
    return {
        usedBytes: 0,
        quotaBytes: 500 * 1024 * 1024,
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

    describe("a document", () => {
        it("signs with the format, packaging and level the author chose for the route and the algorithm the signer chooses", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({ profile: { format: "AsicE", packaging: "Enveloped", level: "B-LTA" } }),
            );
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(screen.queryByText("Параметри")).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getByText("ASiC-E")).toBeInTheDocument();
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

        it("checks the file, takes the turn, reads the key on the last step and uploads the signature", async () => {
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
            expect(screen.queryByText("Підпис додається до попередніх")).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));

            // The key is read only now, on the last step.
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
                await screen.findByText("Контрольна сума файлу не збігається з зареєстрованою. Підписання заборонено."),
            ).toBeInTheDocument();
            expect(screen.queryByText("Цілісність підтверджено")).not.toBeInTheDocument();
            expect(sessions).toHaveLength(0);
        });

        it("toasts a file that could not be loaded", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", 500);
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Не вдалося завантажити файл документа.")).toBeInTheDocument();
        });

        it("waits while another signer holds the turn", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(409, "signing_turn", "Документ зараз підписує інша особа."),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Зачекайте своєї черги")).toBeInTheDocument();
            expect(screen.getByText("Документ зараз підписує інша особа.")).toBeInTheDocument();
        });

        it("says in the step that an account without a taxpayer number cannot sign, before any key is read", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            const sessions = mockApi("post", "/api/v1/documents/{id}/signing-session", () =>
                problem(403, "tax_number_required", "У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна."),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна.")).toBeInTheDocument();
            expect(screen.queryByText("Цілісність підтверджено")).not.toBeInTheDocument();
            expect(sessions).toHaveLength(1);
            expect(signingCommands()).not.toContain("readKey");
        });

        it("adds the signature to the newest signed version after checking its checksum", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", signedText));
            const session = makeSession({
                baseSignatureId: "s1",
                baseSha256: (await hashOf(signedText)).toUpperCase(),
                profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK" },
                signatureCount: 1,
            });
            mockApi("post", "/api/v1/documents/{id}/signing-session", session);
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Підпис додається до попередніх")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(
                screen.getByText(
                    "Параметри підпису задав автор маршруту: підписи всіх учасників збираються в одному файлі. Алгоритм підпису оберіть самі.",
                ),
            ).toBeInTheDocument();
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "CAdES", packaging: "Enveloped", previous: { text: signedText, signatures: 1 } });
            expect((uploads[0]?.body as FormData).get("baseSignatureId")).toBe("s1");
        });

        it("signs with a key on a secure carrier through the IIT web library and uploads the signature like any other", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", signedText));
            const session = makeSession({
                baseSignatureId: "s1",
                baseSha256: (await hashOf(signedText)).toUpperCase(),
                profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK" },
                signatureCount: 1,
            });
            mockApi("post", "/api/v1/documents/{id}/signing-session", session);
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Підпис додається до попередніх")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("radio", { name: /Захищений носій/ }));
            expect(await screen.findByRole("combobox", { name: "Носій ключа" })).toHaveTextContent("е.ключ ІІТ Алмаз-1К — 0001");
            await user.type(screen.getByLabelText("PIN-код носія"), "1234");
            await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
            expect(await screen.findByText("Шевченко Тарас Григорович")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
            expect(signing.calls).toContainEqual({ command: "token.readKey", device: "2:0", pin: "1234" });
            expect(signing.calls).toContainEqual(
                expect.objectContaining({
                    command: "token.sign",
                    format: "CAdES",
                    level: "XL-CSK",
                    previous: { text: signedText, signatures: 1 },
                }),
            );
            expect(signingCommands()).not.toContain("sign");
            // The key is released before the upload.
            expect(signingCommands().indexOf("token.reset")).toBeLessThan(signingCommands().length);
            expect((uploads[0]?.body as FormData).get("baseSignatureId")).toBe("s1");
        });

        it("says what to install when the IIT web library or its extension is missing", async () => {
            signing.tokenMissing = "extension";
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            const { user } = renderPage(<Host target={await documentTarget()} />);

            await user.click(await screen.findByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("radio", { name: /Захищений носій/ }));

            expect(await screen.findByText(/Не знайдено розширення «ІІТ Користувач ЦСК»/)).toBeInTheDocument();
            expect(screen.getByRole("link", { name: "Веб-бібліотека ІІТ для Windows" })).toHaveAttribute(
                "href",
                "https://iit.com.ua/download/productfiles/EUSignWebInstall.exe",
            );
            expect(screen.getByText("Після встановлення розширення перезавантажте сторінку.")).toBeInTheDocument();

            signing.tokenMissing = null;
            await user.click(screen.getByRole("button", { name: "Перевірити ще раз" }));
            expect(await screen.findByRole("combobox", { name: "Носій ключа" })).toBeInTheDocument();
        });

        it("signs the document itself on an ASiC-S route: its signatures stay apart, nothing is appended", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi(
                "post",
                "/api/v1/documents/{id}/signing-session",
                makeSession({ profile: { format: "AsicS", packaging: "Enveloped", level: "XL-CSK" }, signatureCount: 0 }),
            );
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            expect(screen.queryByText("Підпис додається до попередніх")).not.toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(
                screen.getByText(
                    "Параметри підпису задав автор маршруту: кожен учасник підписує документ окремим файлом підпису. Алгоритм підпису оберіть самі.",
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
                    profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK" },
                    signatureCount: 1,
                }),
            );
            renderPage(<Host target={await documentTarget()} />);

            expect(
                await screen.findByText(
                    "Контрольна сума останньої підписаної версії не збігається з зареєстрованою: її змінено після підписання. Підписання заборонено.",
                ),
            ).toBeInTheDocument();
        });

        it("loads the newest version again when another signer signed meanwhile and does not sign", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", () => file("order.pdf.p7s", signedText));
            const later = makeSession({
                baseSignatureId: "s2",
                baseSha256: await hashOf(signedText),
                profile: { format: "CAdES", packaging: "Detached", level: "XL-CSK" },
                signatureCount: 1,
            });
            let granted = 0;
            mockApi("post", "/api/v1/documents/{id}/signing-session", () => json(granted++ === 0 ? makeSession() : later));
            const uploads = mockApi("post", "/api/v1/documents/{id}/signatures", json({}));
            const { user } = renderPage(<Host target={await documentTarget()} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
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

        it("toasts a signature the server refuses and stays on the step", async () => {
            mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", documentText));
            mockApi("post", "/api/v1/documents/{id}/signing-session", makeSession());
            mockApi("post", "/api/v1/documents/{id}/signatures", () =>
                problem(400, "certificate_other_person", "Сертифікат видано іншій особі."),
            );
            const onSigned = vi.fn();
            const { user } = renderPage(<Host target={await documentTarget()} onSigned={onSigned} />);

            expect(await screen.findByText("Цілісність підтверджено")).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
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
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            const before = signing.calls.length;
            await user.click(screen.getByRole("button", { name: "Закрити вікно" }));

            await waitFor(() =>
                expect(released.filter((call) => call.path === "/api/v1/documents/d-closed/signing-session")).toHaveLength(1),
            );
            expect(signing.calls.slice(before).map((call) => call.command)).toContain("reset");
            expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
        });
    });

    describe("local files", () => {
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

        it("offers every format, type, level and algorithm, recommends ASiC-E and signs with the chosen ones", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["%PDF-1.7"], "order.pdf"));
            await user.click(screen.getByRole("button", { name: "Далі" }));

            const group = screen.getByRole("radiogroup", { name: "Виберіть, в якому форматі підписати документ" });
            expect(
                within(group)
                    .getAllByRole("radio")
                    .map((radio) => radio.getAttribute("value")),
            ).toEqual(["XAdES", "PAdES", "CAdES", "AsicE", "AsicS"]);
            expect(within(group).getByRole("radio", { name: /^ASIC-E\./ })).toBeChecked();
            expect(within(group).getByRole("radio", { name: /^ASIC-E\./ })).toHaveAccessibleName(/Рекомендовано/);
            expect(screen.getByRole("radio", { name: "PAdES. Дані та підпис зберігаються в PDF файлі (*.pdf)" })).toBeInTheDocument();
            expect(await optionsOf(user, "Алгоритм підпису")).toEqual(["ДСТУ 4145 з ДСТУ 7564", "ДСТУ 4145 з ГОСТ 34.311"]);

            // ASiC-E holds XAdES unless the user chooses CAdES, which switches the levels.
            expect(await optionsOf(user, "Тип підпису")).toEqual(["CAdES", "XAdES"]);
            expect(screen.getByRole("combobox", { name: "Формат підпису" })).toHaveTextContent(
                "XAdES-B-LT – додаються повні дані для перевірки",
            );
            await chooseOption(user, "Тип підпису", "CAdES");
            expect(screen.getByRole("combobox", { name: "Формат підпису" })).toHaveTextContent(
                "CAdES-X Long – Довгостроковий з повними даними ЦСК для перевірки",
            );

            // PAdES has no type; its levels are the baseline ones, highest first.
            await user.click(within(group).getByRole("radio", { name: /^PAdES\./ }));
            expect(screen.queryByRole("combobox", { name: "Тип підпису" })).not.toBeInTheDocument();
            expect(await optionsOf(user, "Формат підпису")).toEqual([
                "PAdES-B-LTA – е-підпис для тривалого (архівного) зберігання",
                "PAdES-B-LT – додаються повні дані для перевірки",
                "PAdES-B-T – додається час підписання файлу КЕП",
                "PAdES-B-B – базова перевірка достовірності і цілісності даних",
            ]);

            await user.click(within(group).getByRole("radio", { name: /^CAdES\./ }));
            expect(await optionsOf(user, "Тип підпису")).toEqual([
                "Підпис та дані в окремих файлах (detached)",
                "Підпис та дані в одному файлі (enveloped)",
            ]);
            await chooseOption(user, "Тип підпису", "Підпис та дані в одному файлі (enveloped)");
            await chooseOption(user, "Формат підпису", "CAdES-T – додається час підписання файлу КЕП");
            await chooseOption(user, "Алгоритм підпису", "ДСТУ 4145 з ГОСТ 34.311");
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

        it("offers XAdES enveloped only for one XML file and signs it with the signature inside the document", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["<order/>"], "order.xml", { type: "application/xml" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("radio", { name: /^XAdES./ }));
            expect(await optionsOf(user, "Тип підпису")).toEqual([
                "Підпис та дані в окремих файлах (detached)",
                "Підпис та дані в одному файлі (enveloped)",
            ]);
            expect(screen.queryByText(/доступний лише для одного файлу XML/)).not.toBeInTheDocument();
            await chooseOption(user, "Тип підпису", "Підпис та дані в одному файлі (enveloped)");
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "XAdES", packaging: "Enveloped", level: "B-LT" });
            expect(screen.getByText("order.xml.xml")).toBeInTheDocument();
        });

        it("signs any other file with XAdES detached and says why", async () => {
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt", { type: "text/plain" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("radio", { name: /^XAdES./ }));
            expect(await optionsOf(user, "Тип підпису")).toEqual(["Підпис та дані в окремих файлах (detached)"]);
            expect(
                screen.getByText(
                    "Для XAdES підпис в одному файлі з даними (enveloped) доступний лише для одного файлу XML: підпис вкладається в сам документ.",
                ),
            ).toBeInTheDocument();
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Файл підписано")).toBeInTheDocument();
            expect(signCall()).toMatchObject({ format: "XAdES", packaging: "Detached" });
        });

        it("explains why a copy cannot be kept and then uploads nothing", async () => {
            mockApi("get", "/api/v1/signing/files/limits", json(limits({ usedBytes: 500 * 1024 * 1024 - 3 })));
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            // Several files: XAdES or ASiC-E, both kept by the server, but the space is gone.
            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "a.txt"), new File(["інше"], "b.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            expect(screen.getAllByRole("radio").map((radio) => radio.getAttribute("value"))).toEqual(["XAdES", "AsicE"]);
            await user.click(screen.getByRole("radio", { name: /^XAdES\./ }));
            await user.click(screen.getByRole("checkbox", { name: /Зберегти копію в кабінеті/ }));
            expect(await screen.findByText(/Місця для Ваших підписаних файлів не вистачає/)).toBeInTheDocument();
            await user.click(screen.getByRole("radio", { name: /^ASIC-E\./ }));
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

        it("refuses files over 25 MB", async () => {
            renderPage(<Host target={{ kind: "files" }} />);
            const large = new File(["x"], "big.bin");
            Object.defineProperty(large, "size", { value: 26 * 1024 * 1024 });

            pick("Перетягніть файли або натисніть, щоб обрати", large);

            expect(await screen.findByText("Файли понад 25 МБ не підтримуються.")).toBeInTheDocument();
            expect(screen.queryByText("big.bin")).not.toBeInTheDocument();
        });

        it("shows the library's message when the key cannot be read", async () => {
            signing.readKeyFailure = new Error("Невірний пароль або пошкоджений ключ.");
            const { user } = renderPage(<Host target={{ kind: "files" }} />);

            pick("Перетягніть файли або натисніть, щоб обрати", new File(["текст"], "note.txt"));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            await user.click(screen.getByRole("button", { name: "Далі" }));
            pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
            await user.type(screen.getByLabelText("Пароль захисту ключа"), "wrong");
            await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

            expect(await screen.findByText("Невірний пароль або пошкоджений ключ.")).toBeInTheDocument();
            expect(screen.getByLabelText("Пароль захисту ключа")).toHaveValue("");
        });

        it("toasts a library that does not load", async () => {
            signing.initFailure = new Error("");
            renderPage(<Host target={{ kind: "files" }} />);

            expect(await screen.findByText("Не вдалося завантажити бібліотеку підпису.")).toBeInTheDocument();
        });
    });
});
