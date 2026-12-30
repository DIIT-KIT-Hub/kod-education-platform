import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SigningError } from "@/shared/signing/client";
import { keyIdleLimit } from "@/shared/signing/keyIdle";
import { makeProfile, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { resetSigning, signing, signingCommands } from "@/test/signing";
import { makeResolution } from "@/features/documents/testing/resolutions";
import { DocumentResolutions } from "./DocumentResolutions";

vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/**
 * Shows a document with one resolution.
 * @param resolution The resolution.
 * @returns The rendered section.
 */
function show(resolution: Schemas["ResolutionDto"]) {
    mockApi("get", "/api/v1/documents/{id}/resolutions", { items: [resolution], canCreate: false, requiresSignature: true });
    return renderPage(<DocumentResolutions documentId="doc-1" />);
}

describe("a signed resolution", () => {
    it("signs exactly the statement on the screen and releases the key", async () => {
        const text = "Доручення до документа\nТекст доручення: Підготувати кошторис";
        const data = btoa(String.fromCharCode(...new TextEncoder().encode(text)));
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
        const issued = mockApi("post", "/api/v1/resolutions/{id}/statement", {
            token: "statement-token",
            data,
            expiresAt: "2027-01-08T10:10:00Z",
        });
        const signed = mockApi("post", "/api/v1/resolutions/{id}/signature", 204);
        const { user } = show(makeResolution({ state: "Draft", requiresSignature: true, canSign: true }));

        expect(await screen.findByText("Чекає на підпис")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Підписати й надіслати" }));
        const window = within(await screen.findByRole("dialog", { name: "Підписати доручення" }));
        const input = (await window.findByText("Оберіть файл ключа")).closest("label")?.querySelector('input[type="file"]');
        fireEvent.change(input as HTMLInputElement, { target: { files: [new File(["key"], "Key-6.dat")] } });
        await user.type(window.getByLabelText("Пароль ключа"), "secret");
        await user.click(window.getByRole("button", { name: "Зчитати ключ" }));
        await user.click(await window.findByRole("button", { name: "Перейти до заяви" }));

        await waitFor(() => expect(window.getByRole("region", { name: "Текст заяви до доручення" }).textContent).toBe(text));
        expect(issued[0]?.body).toEqual({ revision: 3 });
        expect(window.getByRole("button", { name: "Підписати заяву" })).toBeDisabled();
        await user.click(window.getByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
        await user.click(window.getByRole("button", { name: "Підписати заяву" }));

        expect(await screen.findByText("Доручення підписано й надіслано виконавцям")).toBeInTheDocument();
        expect(signing.calls.find((item) => item.command === "sign")).toMatchObject({
            format: "CAdES",
            packaging: "Enveloped",
            files: [{ text }],
        });
        expect(signed[0]?.body).toEqual({ token: "statement-token", signature: btoa(String.fromCharCode(...signing.signature)) });
        expect(signingCommands().lastIndexOf("reset")).toBeGreaterThan(signingCommands().indexOf("sign"));
    });

    it("marks what changed after the signature and shows what was signed", async () => {
        mockApi("get", "/api/v1/resolutions/{id}/signatures/{signatureId}", {
            id: "sig-1",
            statement: "Строк виконання: 2027-01-12",
            signedAt: "2027-01-08T10:00:00Z",
            certificateIssuer: "КНЕДП «Тест»",
            certificateSerialNumber: "5E984D",
            isCurrent: false,
        });
        const { user } = show(
            makeResolution({ canSign: true, signatures: [{ id: "sig-1", signedAt: "2027-01-08T10:00:00Z", isCurrent: false }] }),
        );

        expect(await screen.findByText("Змінено після підпису")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /^Показати підписану заяву/ }));
        const window = within(await screen.findByRole("dialog", { name: "Підписана заява" }));

        expect(await window.findByText("Строк виконання: 2027-01-12")).toBeInTheDocument();
        expect(window.getByText("Сертифікат: КНЕДП «Тест», № 5E984D")).toBeInTheDocument();
        expect(window.getByRole("link", { name: "Завантажити файл підпису" }).getAttribute("href")).toContain(
            "/api/v1/resolutions/res-1/signatures/sig-1/file",
        );
    });
});

/** The statement of the resolution. */
const statementText = "Доручення до документа\nТекст доручення: Підготувати кошторис";

/**
 * A text as the server sends the bytes to sign.
 * @param text The text.
 * @returns The bytes in base64.
 */
const base64 = (text: string) => btoa(String.fromCharCode(...new TextEncoder().encode(text)));

/**
 * Opens the window of the signing and reads the key in it.
 * @param isBound Whether the taxpayer number is confirmed already.
 * @param data The statement as the server sends it.
 * @returns The page and the queries of the window.
 */
async function openWithKey(isBound = true, data = base64(statementText)) {
    mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: isBound }));
    mockApi(
        "post",
        "/api/v1/signing/tax-number/challenge",
        isBound
            ? { confirmed: true, challenge: null, data: null, expiresAt: null }
            : { confirmed: false, challenge: "challenge-1", data: base64("Заява про РНОКПП"), expiresAt: "2027-01-08T10:10:00Z" },
    );
    const issued = mockApi("post", "/api/v1/resolutions/{id}/statement", {
        token: "statement-token",
        data,
        expiresAt: "2027-01-08T10:10:00Z",
    });
    const page = show(makeResolution({ state: "Draft", requiresSignature: true, canSign: true }));
    await page.user.click(await screen.findByRole("button", { name: "Підписати й надіслати" }));
    const window = within(await screen.findByRole("dialog", { name: "Підписати доручення" }));

    /** Chooses the key file, types the password and reads the key. */
    async function readKey(): Promise<void> {
        const input = (await window.findByText("Оберіть файл ключа")).closest("label")?.querySelector('input[type="file"]');
        fireEvent.change(input as HTMLInputElement, { target: { files: [new File(["key"], "Key-6.dat")] } });
        await page.user.type(window.getByLabelText("Пароль ключа"), "secret");
        await page.user.click(window.getByRole("button", { name: "Зчитати ключ" }));
        await window.findByRole("button", { name: "Перейти до заяви" });
    }

    await readKey();
    return { ...page, window, issued, readKey };
}

describe("the signing of a resolution that does not go straight", () => {
    beforeEach(() => resetSigning());

    it("signs nothing when the person declines the statement about the taxpayer number", async () => {
        const { user, window, issued } = await openWithKey(false);

        await user.click(window.getByRole("button", { name: "Перейти до заяви" }));
        const question = within(await screen.findByRole("dialog", { name: "Підписати заяву про РНОКПП?" }));
        await user.click(question.getByRole("button", { name: "Скасувати" }));

        expect(await screen.findByText("Ви не підписали заяву про РНОКПП, тому доручення не підписано.")).toBeInTheDocument();
        expect(signingCommands()).not.toContain("sign");
        expect(issued).toHaveLength(0);
    });

    it("binds the taxpayer number first and then shows the statement of the resolution", async () => {
        const bound = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
        const { user, window } = await openWithKey(false);

        await user.click(window.getByRole("button", { name: "Перейти до заяви" }));
        const question = within(await screen.findByRole("dialog", { name: "Підписати заяву про РНОКПП?" }));
        await user.click(question.getByRole("checkbox"));
        await user.click(question.getByRole("button", { name: "Підписати заяву" }));

        const region = await window.findByRole("region", { name: "Текст заяви до доручення" });
        expect(region).toHaveTextContent("Підготувати кошторис");
        await waitFor(() => expect(region).toHaveFocus());
        expect(bound).toHaveLength(1);
    });

    it("shows no statement whose bytes are not the text on the screen", async () => {
        const { user, window } = await openWithKey(true, btoa("\xff\xfe"));

        await user.click(window.getByRole("button", { name: "Перейти до заяви" }));

        expect(await screen.findByText(/^Заяву не вдалося показати саме такою/)).toBeInTheDocument();
        expect(window.queryByRole("region", { name: "Текст заяви до доручення" })).not.toBeInTheDocument();
        expect(signingCommands()).not.toContain("sign");
    });

    it("says why the library did not sign, keeps the key for another try and lets it go when asked", async () => {
        const signed = mockApi("post", "/api/v1/resolutions/{id}/signature", 204);
        const { user, window } = await openWithKey();
        await user.click(window.getByRole("button", { name: "Перейти до заяви" }));
        await user.click(await window.findByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
        signing.signFailure = new SigningError(-1, "Надавач не відповідає.");
        await user.click(window.getByRole("button", { name: "Підписати заяву" }));
        expect(await screen.findByText("Надавач не відповідає.")).toBeInTheDocument();
        expect(signed).toHaveLength(0);

        await user.click(window.getByRole("button", { name: "Інший ключ" }));
        expect(await window.findByText("Оберіть файл ключа")).toBeInTheDocument();
        expect(window.queryByRole("region", { name: "Текст заяви до доручення" })).not.toBeInTheDocument();
        expect(signingCommands()).toContain("reset");
    });

    it("reads the document again when the resolution was changed meanwhile", async () => {
        mockApi("post", "/api/v1/resolutions/{id}/signature", problem(409, "concurrency", "Доручення щойно змінили."));
        const { user, window } = await openWithKey();
        const read = mockApi("get", "/api/v1/documents/{id}/resolutions", {
            items: [makeResolution({ state: "Draft", requiresSignature: true, canSign: true })],
            canCreate: false,
            requiresSignature: true,
        });
        await user.click(window.getByRole("button", { name: "Перейти до заяви" }));
        await user.click(await window.findByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
        await user.click(window.getByRole("button", { name: "Підписати заяву" }));

        expect(await screen.findByText("Доручення щойно змінили.")).toBeInTheDocument();
        await waitFor(() => expect(read.length).toBeGreaterThan(0));
    });

    it("releases a key nobody uses and one of a page that goes away", async () => {
        vi.useFakeTimers({ shouldAdvanceTime: true });
        try {
            const { window, readKey } = await openWithKey();
            act(() => {
                vi.advanceTimersByTime(keyIdleLimit);
            });
            expect(await window.findByText("Оберіть файл ключа")).toBeInTheDocument();
            await readKey();
            act(() => {
                globalThis.dispatchEvent(new Event("pagehide"));
            });
            expect(await window.findByText("Оберіть файл ключа")).toBeInTheDocument();
        } finally {
            vi.useRealTimers();
        }
    });

    it("says that the library did not load", async () => {
        signing.initFailure = new SigningError(-1, "Бібліотеку змінено.");
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        const { user } = show(makeResolution({ state: "Draft", requiresSignature: true, canSign: true }));

        await user.click(await screen.findByRole("button", { name: "Підписати й надіслати" }));

        expect((await screen.findAllByText("Бібліотеку змінено.")).length).toBeGreaterThan(0);
    });
});
