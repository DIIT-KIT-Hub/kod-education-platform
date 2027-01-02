import { act, screen, waitFor, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { sha256 } from "@/shared/signing/formats";
import { SigningError } from "@/shared/signing/client";
import { keyIdleLimit } from "@/shared/signing/keyIdle";
import { activateLocale } from "@/shared/i18n/i18n";
import { makeAuthContext, type Schemas } from "@/test/factories";
import { captureDownloads } from "@/test/downloads";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem } from "@/test/server";
import { resetSigning, signing, signingCommands } from "@/test/signing";
import { SignPage } from "./SignPage";

vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/** The statement the server asks to sign. */
const statement = "Підтверджую, що запрошення надіслано мені.";

/** The visit the server knows now. */
let visit: Schemas["ExternalVisitDto"] | null = null;

/** The document the server shows now. */
let document: Schemas["ExternalDocumentDto"];

/** The code of the visit's step before the proof. */
const unproven: Schemas["ExternalVisitDto"] = {
    stage: "Identification",
    organization: "Фонд",
    needsTaxNumber: true,
    needsEdrpou: false,
    european: false,
};

/**
 * Encodes a text as the base64 of its UTF-8.
 * @param text The text.
 * @returns The base64.
 */
function base64(text: string): string {
    return btoa(String.fromCharCode(...new TextEncoder().encode(text)));
}

beforeEach(async () => {
    resetSigning();
    visit = null;
    document = {
        organization: "Фонд",
        authorName: "Шевченко Тарас Григорович",
        signerName: "Мельник Анна Іванівна",
        registrationNumber: "2026/0001",
        title: "Договір оренди",
        sentAt: "2026-12-01T10:00:00Z",
        fileName: "lease.pdf",
        fileSize: 4,
        fileSha256: await sha256(new TextEncoder().encode("file").buffer),
        contentType: "application/pdf",
        signature: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
        signatureCount: 0,
        canAct: true,
        expiresAt: "2026-12-15T10:00:00Z",
        signedAt: null,
        availableUntil: null,
        european: false,
    };
    mockApi("get", "/api/v1/external-signing/info", { siteUrl: "https://odc.example", senderDomain: "odc.example", externalSigning: true });
    mockApi("get", "/api/v1/external-signing/session", () => json({ requestToken: visit ? "visit-token" : "first-token", visit }));
    mockApi("get", "/api/v1/external-signing/document", () => json(document));
});

afterEach(() => activateLocale("uk"));

/**
 * Opens the page.
 * @param url The address.
 * @returns The page.
 */
const open = (url = "/sign") => renderPage(<SignPage />, { path: "/sign", url, user: null });

/**
 * Reads a key in the panel.
 * @param user Clicks and types.
 */
async function readKey(user: UserEvent): Promise<void> {
    await waitFor(() => expect(window.document.querySelector("input[type=file]")).not.toBeNull());
    await user.upload(window.document.querySelector("input[type=file]") as HTMLInputElement, new File(["key"], "Key-6.dat"));
    await user.type(screen.getByLabelText("Пароль ключа"), "secret");
    await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
}

describe("SignPage", () => {
    it("takes the code out of the address and sends it only when the person says so", async () => {
        const codes = mockApi("post", "/api/v1/external-signing/code", () => {
            visit = unproven;
            return new Response(null, { status: 204 });
        });
        const { user, router } = open("/sign#ORG-ABCDE-12345");

        expect(await screen.findByRole("textbox", { name: "Код запрошення" })).toHaveValue("ORG-ABCDE-12345");
        expect(router.state.location.hash).toBe("");
        expect(codes).toHaveLength(0);

        await user.click(screen.getByRole("button", { name: "Продовжити" }));
        expect(await screen.findByRole("heading", { name: "Підтвердьте особу" })).toHaveFocus();
        expect(codes[0]?.body).toEqual({ code: "ORG-ABCDE-12345" });
        expect(codes[0]?.headers.get("X-CSRF-TOKEN")).toBe("first-token");
        // Nothing of the document is known before the proof.
        expect(screen.queryByText("Договір оренди")).not.toBeInTheDocument();
    });

    it("tells a person who never heard of it what the cabinet is", async () => {
        open();
        expect(await screen.findByText(/^КОД — це кабінет організаційних документів/)).toBeInTheDocument();
    });

    it("keeps the code of the letter when the person changes the language, and sends it nowhere", async () => {
        const remembered = mockApi("post", "/api/v1/auth/language");
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null, "en"));
        const { user, router } = open("/sign#ORG-ABCDE-12345");
        expect(await screen.findByRole("textbox", { name: "Код запрошення" })).toHaveValue("ORG-ABCDE-12345");

        await user.click(screen.getByRole("button", { name: "English" }));

        expect(await screen.findByRole("button", { name: "Українська" })).toBeInTheDocument();
        expect(screen.getByRole("textbox")).toHaveValue("ORG-ABCDE-12345");
        expect(remembered[0]?.body).toEqual({ language: "en" });
        expect(remembered[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        expect(router.state.location.hash).toBe("");
    });

    it("tells that a code opens nothing", async () => {
        mockApi("post", "/api/v1/external-signing/code", problem(404, "invitation_unavailable", "За цим кодом немає чинного запрошення."));
        const { user } = open();
        await user.click(await screen.findByRole("button", { name: "Продовжити" }));
        expect(await screen.findByText("Введіть код із листа.")).toBeInTheDocument();

        await user.type(screen.getByRole("textbox", { name: "Код запрошення" }), "ORG-1");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));
        expect(await screen.findByText("За цим кодом немає чинного запрошення.")).toBeInTheDocument();
    });

    it("shows the statement whole and signs it only after the person agreed", async () => {
        visit = unproven;
        mockApi("post", "/api/v1/external-signing/challenge", {
            challenge: "challenge-1",
            data: base64(statement),
            expiresAt: "2026-12-01T10:10:00Z",
        });
        const proofs = mockApi("post", "/api/v1/external-signing/identification", () => {
            visit = { ...unproven, stage: "Document" };
            return new Response(null, { status: 204 });
        });
        const { user } = open();
        await readKey(user);
        await user.click(await screen.findByRole("button", { name: "Підтвердити особу" }));
        const dialog = within(await screen.findByRole("dialog"));
        expect(dialog.getByText(statement)).toBeInTheDocument();
        expect(signingCommands()).not.toContain("sign");

        await user.click(dialog.getByRole("checkbox"));
        await user.click(dialog.getByRole("button", { name: "Підписати заяву" }));
        expect(await screen.findByRole("heading", { name: "Договір оренди" })).toBeInTheDocument();
        expect(proofs[0]?.body).toEqual({ challenge: "challenge-1", signature: btoa(String.fromCharCode(...signing.signature)) });
        expect(signing.calls.find((call) => call.command === "sign")).toMatchObject({
            packaging: "Enveloped",
            files: [{ text: statement }],
        });
        // The key read for the proof serves the document too.
        expect(screen.getByRole("button", { name: "Підписати документ" })).toBeEnabled();
    });

    it("lets a key go that nobody uses, and signs no statement left unanswered (review R6-E06)", async () => {
        visit = unproven;
        mockApi("post", "/api/v1/external-signing/challenge", {
            challenge: "challenge-1",
            data: base64(statement),
            expiresAt: "2026-12-01T10:10:00Z",
        });
        // The clock runs by itself, and the test moves it on.
        vi.useFakeTimers({ shouldAdvanceTime: true });
        try {
            const { user } = open();
            await readKey(user);
            await screen.findByRole("button", { name: "Підтвердити особу" });
            act(() => {
                vi.advanceTimersByTime(keyIdleLimit);
            });
            expect(signingCommands()).toContain("reset");

            await readKey(user);
            await user.click(await screen.findByRole("button", { name: "Підтвердити особу" }));
            expect(await screen.findByRole("dialog")).toBeInTheDocument();
            act(() => {
                vi.advanceTimersByTime(keyIdleLimit);
            });
            await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
            expect(screen.getByRole("button", { name: "Зчитати ключ" })).toBeInTheDocument();
            expect(signingCommands()).not.toContain("sign");
        } finally {
            vi.useRealTimers();
        }
    });

    it("keeps the reason on the page when the key is another person's", async () => {
        visit = unproven;
        mockApi("post", "/api/v1/external-signing/challenge", {
            challenge: "challenge-1",
            data: base64(statement),
            expiresAt: "2026-12-01T10:10:00Z",
        });
        mockApi(
            "post",
            "/api/v1/external-signing/identification",
            problem(400, "external_key_mismatch", "Цей ключ не належить запрошеній особі."),
        );
        const { user } = open();
        await readKey(user);
        await user.click(await screen.findByRole("button", { name: "Підтвердити особу" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("checkbox"));
        await user.click(dialog.getByRole("button", { name: "Підписати заяву" }));

        expect(await screen.findByText("Цей ключ не належить запрошеній особі.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Зчитати ключ" })).toBeInTheDocument();
        expect(signingCommands()).toContain("reset");
    });

    it("signs the checked file and offers the signed one", async () => {
        visit = { ...unproven, stage: "Document" };
        mockApi("post", "/api/v1/external-signing/document/signing-session", {
            baseSignatureId: null,
            baseSha256: null,
            profile: document.signature,
            signatureCount: 0,
            turnExpiresAt: "2026-12-01T10:10:00Z",
        });
        mockApi("get", "/api/v1/external-signing/document/file", () => file("lease.pdf"));
        const uploads = mockApi("post", "/api/v1/external-signing/document/signatures", () => {
            document = {
                ...document,
                signedAt: "2026-12-01T10:05:00Z",
                canAct: false,
                availableUntil: "2026-12-31T10:00:00Z",
                signatureCount: 1,
            };
            return new Response(null, { status: 201 });
        });
        const { user } = open();
        await readKey(user);
        await user.click(await screen.findByRole("button", { name: "Підписати документ" }));

        expect(await screen.findByRole("heading", { name: "Документ підписано" })).toHaveFocus();
        expect(uploads).toHaveLength(1);
        expect(uploads[0]?.headers.get("X-CSRF-TOKEN")).toBe("visit-token");
        expect(screen.getByRole("link", { name: "Завантажити підписаний файл" })).toHaveAttribute(
            "href",
            "/api/v1/external-signing/document/signed-file",
        );
        expect(screen.queryByRole("button", { name: "Підписати документ" })).not.toBeInTheDocument();
        // The key was let go before the signature was sent.
        expect(signingCommands()).toContain("reset");
    });

    it("sends a refusal with its reason", async () => {
        visit = { ...unproven, stage: "Document" };
        const refusals = mockApi("post", "/api/v1/external-signing/document/refusal", () => {
            visit = null;
            return new Response(null, { status: 204 });
        });
        const { user } = open();
        await user.click(await screen.findByRole("button", { name: "Відмовитися від підпису" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox"), "Невірна сума");
        await user.click(dialog.getByRole("button", { name: "Відмовитися" }));

        expect(await screen.findByRole("heading", { name: "Ви відмовилися від підпису" })).toHaveFocus();
        expect(refusals[0]?.body).toEqual({ reason: "Невірна сума" });
    });

    it("asks for the code again once the visit is over", async () => {
        visit = { ...unproven, stage: "Document" };
        mockApi("post", "/api/v1/external-signing/document/refusal", () => {
            visit = null;
            return problem(401, "invitation_unavailable", "Запрошення більше не діє.");
        });
        const { user } = open();
        await user.click(await screen.findByRole("button", { name: "Відмовитися від підпису" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox"), "Невірна сума");
        await user.click(dialog.getByRole("button", { name: "Відмовитися" }));

        expect(await screen.findByText("Сеанс завершено")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Код запрошення" })).toHaveValue("");
    });

    it("says that the document does not wait for the person", async () => {
        visit = { ...unproven, stage: "Document" };
        document = { ...document, canAct: false };
        open();

        expect(await screen.findByText("Документ зараз не очікує Вашого підпису")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Зчитати ключ" })).not.toBeInTheDocument();
    });

    it("says that the operator switched the signing by invitation off", async () => {
        mockApi("get", "/api/v1/external-signing/info", {
            siteUrl: "https://odc.example",
            senderDomain: null,
            externalSigning: false,
            publicSigning: true,
        });
        open();

        expect(await screen.findByText("Підписання за запрошенням вимкнено")).toBeInTheDocument();
        // Not a dead end: the way to the cabinet.
        expect(screen.getByRole("link", { name: "До сторінки входу" })).toHaveAttribute("href", "/");
        expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
        expect(screen.queryByText("Що буде далі")).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Підписати файл без входу" })).toHaveAttribute("href", "/sign-file");
    });

    it("stays while the visit could not be ended", async () => {
        visit = { ...unproven, stage: "Document" };
        // A failure without a message of its own: the page says what could not be done.
        mockApi("delete", "/api/v1/external-signing/session", problem(500, "error", ""));
        const { user } = open();
        await user.click(await screen.findByRole("button", { name: "Завершити роботу із запрошенням" }));

        expect(await screen.findByText(/^Не вдалося завершити роботу із запрошенням/)).toBeInTheDocument();
        expect(screen.queryByText("Роботу із запрошенням завершено")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Завершити роботу із запрошенням" })).toBeEnabled();
    });

    it("says why the document did not open and tries again", async () => {
        visit = { ...unproven, stage: "Document" };
        let isDown = true;
        mockApi("get", "/api/v1/external-signing/document", () =>
            isDown ? problem(503, "organization_unavailable", "Організація тимчасово недоступна.") : json(document),
        );
        const { user } = open();

        expect(await screen.findByRole("heading", { name: "Не вдалося відкрити документ" })).toBeInTheDocument();
        expect(screen.getAllByText("Організація тимчасово недоступна.").length).toBeGreaterThan(0);
        isDown = false;
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        expect(await screen.findByRole("heading", { name: "Договір оренди" })).toBeInTheDocument();
    });

    it("asks for the code again when the visit ended before the document opened", async () => {
        visit = { ...unproven, stage: "Document" };
        mockApi("get", "/api/v1/external-signing/document", () => problem(401, "invitation_unavailable", "Запрошення більше не діє."));
        const { user } = open();
        await screen.findByRole("heading", { name: "Не вдалося відкрити документ" });
        visit = null;

        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        expect(await screen.findByRole("textbox", { name: "Код запрошення" })).toBeInTheDocument();
    });

    it("looks again whether the document waits for the person", async () => {
        visit = { ...unproven, stage: "Document" };
        document = { ...document, canAct: false };
        const { user } = open();
        await screen.findByText("Документ зараз не очікує Вашого підпису");
        mockApi("get", "/api/v1/external-signing/document", () =>
            problem(503, "organization_unavailable", "Організація тимчасово недоступна."),
        );
        await user.click(screen.getByRole("button", { name: "Оновити" }));
        expect(await screen.findByText("Організація тимчасово недоступна.")).toBeInTheDocument();
        // What was loaded stays on the page.
        expect(screen.getByRole("heading", { name: "Договір оренди" })).toBeInTheDocument();

        document = { ...document, canAct: true };
        mockApi("get", "/api/v1/external-signing/document", () => json(document));
        await user.click(screen.getByRole("button", { name: "Оновити" }));

        expect(await screen.findByRole("button", { name: "Відмовитися від підпису" })).toBeInTheDocument();
    });

    it("forgets the key and closes the question of a refusal", async () => {
        visit = { ...unproven, stage: "Document" };
        const { user } = open();
        await readKey(user);
        await user.click(await screen.findByRole("button", { name: "Інший ключ" }));
        expect(await screen.findByLabelText("Пароль ключа")).toBeInTheDocument();
        expect(signingCommands()).toContain("reset");

        await user.click(screen.getByRole("button", { name: "Відмовитися від підпису" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Скасувати" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    describe("a signing that fails", () => {
        /**
         * Answers the turn and the file, then the upload of the signature.
         * @param answer The answer to the signature.
         * @returns The uploads.
         */
        function serveSigning(answer: () => Response) {
            visit = { ...unproven, stage: "Document" };
            mockApi("post", "/api/v1/external-signing/document/signing-session", {
                baseSignatureId: null,
                baseSha256: null,
                profile: document.signature,
                signatureCount: 0,
                turnExpiresAt: "2026-12-01T10:10:00Z",
            });
            mockApi("delete", "/api/v1/external-signing/document/signing-session");
            mockApi("get", "/api/v1/external-signing/document/file", () => file("lease.pdf"));
            return mockApi("post", "/api/v1/external-signing/document/signatures", answer);
        }

        it("shows the server's refusal and reads the document again", async () => {
            const uploads = serveSigning(() => {
                document = { ...document, canAct: false };
                return problem(409, "document_changed", "Документ змінено, підпишіть його чинну версію.");
            });
            const { user } = open();
            await readKey(user);
            await user.click(await screen.findByRole("button", { name: "Підписати документ" }));

            expect(await screen.findByText("Документ змінено, підпишіть його чинну версію.")).toBeInTheDocument();
            expect(await screen.findByText("Документ зараз не очікує Вашого підпису")).toBeInTheDocument();
            expect(uploads).toHaveLength(1);
        });

        it("shows what the library says and uploads nothing", async () => {
            const uploads = serveSigning(() => json({}));
            signing.signFailure = new SigningError(-1, "Сертифікат ключа прострочено.");
            const { user } = open();
            await readKey(user);
            await user.click(await screen.findByRole("button", { name: "Підписати документ" }));

            expect(await screen.findByText("Сертифікат ключа прострочено.")).toBeInTheDocument();
            expect(uploads).toHaveLength(0);
        });

        it("asks for the code again when the visit is over", async () => {
            serveSigning(() => {
                visit = null;
                return problem(401, "invitation_unavailable", "Запрошення більше не діє.");
            });
            const { user } = open();
            await readKey(user);
            await user.click(await screen.findByRole("button", { name: "Підписати документ" }));

            expect(await screen.findByRole("textbox", { name: "Код запрошення" })).toBeInTheDocument();
        });

        it("says that the signature is kept when only the page could not be read again", async () => {
            serveSigning(() => {
                mockApi("get", "/api/v1/external-signing/document", () => problem(503, "organization_unavailable", "Недоступно."));
                return new Response(null, { status: 201 });
            });
            const { user } = open();
            await readKey(user);
            await user.click(await screen.findByRole("button", { name: "Підписати документ" }));

            expect(await screen.findByText(/Ваш підпис збережено, але сторінку не вдалося оновити/)).toBeInTheDocument();
        });
    });

    describe("a person with a key issued in the EU", () => {
        /** The step before the proof. */
        const european: Schemas["ExternalVisitDto"] = { ...unproven, needsTaxNumber: false, european: true };

        /** The signature of a route for recipients in the EU. */
        const profile: Schemas["SignatureProfileDto"] = { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: true };

        /** The signed version another person left. */
        const otherSignature = "0193e0a0-0000-7000-8000-000000000001";

        /**
         * The file the person chooses on the page.
         * @param user Chooses it.
         * @param name Its name.
         */
        async function choose(user: UserEvent, name: string): Promise<void> {
            await user.upload(window.document.querySelector("input[type=file]") as HTMLInputElement, new File(["signed"], name));
        }

        /**
         * A signing session.
         * @param baseSignatureId The newest signature, if there is one.
         * @returns The session.
         */
        const session = (baseSignatureId: string | null = null): Schemas["SigningSessionDto"] => ({
            baseSignatureId,
            baseSha256: baseSignatureId && "0".repeat(64),
            profile,
            signatureCount: baseSignatureId ? 1 : 0,
            turnExpiresAt: "2026-12-01T10:10:00Z",
        });

        /**
         * Opens the document of such a person.
         * @param answer The answer to the signed file.
         * @returns The page, the turns given up and the uploads.
         */
        function openDocument(answer: () => Response) {
            visit = { ...european, stage: "Document" };
            document = { ...document, european: true, signature: profile };
            const givenUp = mockApi("delete", "/api/v1/external-signing/document/signing-session");
            const uploads = mockApi("post", "/api/v1/external-signing/document/signatures", answer);
            return { ...open(), givenUp, uploads };
        }

        it("downloads the statement, signs it elsewhere and sends the whole file back", async () => {
            visit = european;
            const saved = captureDownloads();
            mockApi("post", "/api/v1/external-signing/challenge", {
                challenge: "challenge-1",
                data: base64("%PDF"),
                expiresAt: "2026-12-01T10:30:00Z",
                format: "PAdES",
                fileName: "statement.pdf",
                contentType: "application/pdf",
            });
            let refused = true;
            const proofs = mockApi("post", "/api/v1/external-signing/identification", () => {
                if (refused) {
                    return problem(503, "european_validation_unavailable", "Сервіс перевірки не відповідає.");
                }

                visit = { ...european, stage: "Document" };
                document = { ...document, european: true, signature: profile };
                return new Response(null, { status: 204 });
            });
            const { user } = open();
            expect(await screen.findByRole("heading", { name: "Підтвердьте особу" })).toHaveFocus();
            expect(screen.queryByRole("button", { name: "Зчитати ключ" })).not.toBeInTheDocument();

            await user.click(screen.getByRole("button", { name: "Завантажити заяву" }));
            expect(await screen.findByText(/^Створіть у цьому PDF невидимий підпис/)).toBeInTheDocument();
            expect(saved.map(({ name }) => name)).toEqual(["statement.pdf"]);
            expect(screen.getByRole("button", { name: "Надіслати підписану заяву" })).toBeDisabled();

            await choose(user, "statement-signed.pdf");
            await user.click(screen.getByRole("button", { name: "Надіслати підписану заяву" }));
            expect(await screen.findByText("Сервіс перевірки не відповідає.")).toBeInTheDocument();

            // The same file goes again: nothing was wrong with it.
            refused = false;
            await user.click(screen.getByRole("button", { name: "Надіслати підписану заяву" }));
            expect(await screen.findByRole("button", { name: "Почати підписання" })).toBeInTheDocument();
            expect(proofs).toHaveLength(2);
            expect(proofs[1]?.body).toEqual({ challenge: "challenge-1", signature: btoa("signed") });
        });

        it("explains the container for a text statement", async () => {
            visit = european;
            captureDownloads();
            mockApi("post", "/api/v1/external-signing/challenge", {
                challenge: "challenge-1",
                data: base64(statement),
                expiresAt: "2026-12-01T10:30:00Z",
                format: "AsicE",
                fileName: "statement.txt",
                contentType: "text/plain",
            });
            const { user } = open();
            await user.click(await screen.findByRole("button", { name: "Завантажити заяву" }));

            expect(await screen.findByText(/^Підпишіть цей текстовий файл у контейнері ASiC-E/)).toBeInTheDocument();
        });

        it("takes the turn, gives the file and stores what was signed elsewhere", async () => {
            mockApi("post", "/api/v1/external-signing/document/signing-session", session());
            const { user, givenUp, uploads } = openDocument(() => {
                document = { ...document, signedAt: "2026-12-01T10:05:00Z", canAct: false, signatureCount: 1 };
                return new Response(null, { status: 201 });
            });
            await user.click(await screen.findByRole("button", { name: "Почати підписання" }));
            expect(await screen.findByRole("link", { name: "Завантажити файл для підписання" })).toHaveAttribute(
                "href",
                "/api/v1/external-signing/document/file",
            );
            expect(screen.getByText("Формат: PAdES-B-LT.")).toBeInTheDocument();

            await choose(user, "lease-signed.pdf");
            await user.click(screen.getByRole("button", { name: "Надіслати підписаний файл" }));

            expect(await screen.findByRole("heading", { name: "Документ підписано" })).toHaveFocus();
            const form = uploads[0]?.body as FormData;
            expect(form.get("format")).toBe("PAdES");
            expect(form.get("packaging")).toBe("Enveloped");
            expect(form.get("level")).toBe("B-LT");
            expect(form.get("keyMedia")).toBe("External");
            expect(form.get("baseSignatureId")).toBeNull();
            expect((form.get("signature") as File).name).toBe("lease-signed.pdf");
            expect(givenUp).toHaveLength(0);
        });

        it("keeps the reason beside the file when the signature was not taken, and gives the turn up", async () => {
            mockApi("post", "/api/v1/external-signing/document/signing-session", session(otherSignature));
            const { user, givenUp } = openDocument(() =>
                problem(400, "european_signature_not_confirmed", "Звіт EU DSS не підтвердив підпис."),
            );
            await user.click(await screen.findByRole("button", { name: "Почати підписання" }));
            expect(await screen.findByRole("link", { name: "Завантажити файл для підписання" })).toHaveAttribute(
                "href",
                "/api/v1/external-signing/document/signed-file",
            );
            await choose(user, "lease-signed.pdf");
            await user.click(screen.getByRole("button", { name: "Надіслати підписаний файл" }));

            expect(await screen.findByText("Звіт EU DSS не підтвердив підпис.")).toBeInTheDocument();
            expect(screen.getByText("lease-signed.pdf")).toBeInTheDocument();

            await user.click(screen.getByRole("button", { name: "Підписати пізніше" }));
            expect(await screen.findByRole("button", { name: "Почати підписання" })).toBeInTheDocument();
            await waitFor(() => expect(givenUp).toHaveLength(1));
        });

        it("sends nothing when another person signed meanwhile, and gives the new file", async () => {
            let base: string | null = null;
            mockApi("post", "/api/v1/external-signing/document/signing-session", () => json(session(base)));
            const { user, uploads } = openDocument(() => new Response(null, { status: 201 }));
            await user.click(await screen.findByRole("button", { name: "Почати підписання" }));
            await screen.findByRole("link", { name: "Завантажити файл для підписання" });
            await choose(user, "lease-signed.pdf");
            base = otherSignature;
            await user.click(screen.getByRole("button", { name: "Надіслати підписаний файл" }));

            expect(await screen.findByText("Тим часом документ підписав інший підписант")).toBeInTheDocument();
            expect(screen.getByRole("link", { name: "Завантажити файл для підписання" })).toHaveAttribute(
                "href",
                "/api/v1/external-signing/document/signed-file",
            );
            expect(screen.queryByText("lease-signed.pdf")).not.toBeInTheDocument();
            expect(uploads).toHaveLength(0);
        });
    });
});
