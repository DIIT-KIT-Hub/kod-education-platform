import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { captureDownloads } from "@/test/downloads";
import { mockApi } from "@/test/server";
import { resetSigning, signingCommands } from "@/test/signing";
import { SignFilePage } from "./SignFilePage";

/** Where each client of the library was told to ask. */
const asked = vi.hoisted(() => [] as unknown[]);

vi.mock("@/shared/signing/client", async (original) => {
    const { FakeSigningClient } = await import("@/test/signing");
    return {
        ...(await original<typeof import("@/shared/signing/client")>()),
        /** Remembers the addresses it was given. */
        SigningClient: class extends FakeSigningClient {
            /**
             * Creates the client.
             * @param sources The addresses.
             */
            constructor(sources?: unknown) {
                super();
                asked.push(sources);
            }
        },
    };
});

/** What the cabinet tells of itself. */
const about = { siteUrl: "https://odc.example", senderDomain: null, externalSigning: true, publicSigning: true };

/**
 * Chooses a file in the area with a title.
 * @param title The title of the area.
 * @param file The file.
 */
function pick(title: string, file: File): void {
    const input = screen.getByText(title).closest("label")?.querySelector('input[type="file"]');
    if (!(input instanceof HTMLInputElement)) {
        throw new Error(`No file input under "${title}".`);
    }

    fireEvent.change(input, { target: { files: [file] } });
}

/**
 * Signs a visitor's file up to the page with the result.
 * @param user Clicks and types.
 */
async function signFile(user: UserEvent): Promise<void> {
    pick("Перетягніть файли або натисніть, щоб обрати", new File(["text"], "letter.txt"));
    await user.click(await screen.findByRole("button", { name: "Далі" }));
    await user.click(screen.getByRole("button", { name: "Далі" }));
    pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
    await user.type(screen.getByLabelText("Пароль ключа"), "secret");
    await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
    await user.click(await screen.findByRole("button", { name: "Підписати" }));
    expect(await screen.findByText("Підписаний файл є лише на цьому пристрої: завантажте його.")).toBeInTheDocument();
}

/**
 * Whether the browser would ask before the tab closes.
 * @returns Whether it asks.
 */
function asksBeforeClosing(): boolean {
    const closing = new Event("beforeunload", { cancelable: true });
    act(() => void window.dispatchEvent(closing));
    return closing.defaultPrevented;
}

describe("SignFilePage", () => {
    beforeEach(() => {
        resetSigning();
        asked.length = 0;
    });

    // Every request needs a handler, so this also proves that no profile, limit or upload is asked for.
    it("signs a visitor's file in the browser, through the public addresses, and keeps nothing in the cabinet", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        const { user } = renderPage(<SignFilePage />, { user: null });

        expect(screen.getByRole("heading", { level: 1, name: "Підписання файлу без входу" })).toBeInTheDocument();
        expect(screen.getByText("Файли не залишають Ваш пристрій.")).toBeInTheDocument();
        expect(await screen.findByRole("link", { name: "Ввести код запрошення" })).toHaveAttribute("href", "/sign");

        pick("Перетягніть файли або натисніть, щоб обрати", new File(["text"], "letter.txt"));
        await user.click(await screen.findByRole("button", { name: "Далі" }));
        expect(screen.queryByRole("checkbox", { name: /Зберегти копію/ })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Далі" }));
        expect(screen.queryByText("Копія в кабінеті")).not.toBeInTheDocument();

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.type(screen.getByLabelText("Пароль ключа"), "secret");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        await user.click(await screen.findByRole("button", { name: "Підписати" }));

        expect(await screen.findByText("Підписаний файл є лише на цьому пристрої: завантажте його.")).toBeInTheDocument();
        expect(signingCommands()).toContain("sign");
        expect(asked[0]).toMatchObject({ proxy: "/api/v1/public-signing/eusign/proxy" });
    });

    it("asks before the page is left while the signed file is only on it (review R6-E01)", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        const downloads = captureDownloads();
        const { user } = renderPage(<SignFilePage />, { user: null });
        await screen.findByRole("link", { name: "Ввести код запрошення" });
        expect(asksBeforeClosing()).toBe(false);
        await signFile(user);
        expect(asksBeforeClosing()).toBe(true);

        await user.click(screen.getByRole("link", { name: "Ввести код запрошення" }));
        const heading = await screen.findByRole("heading", { name: "Вийти без збереження?" });
        const question = within(heading.closest("dialog") as HTMLElement);
        expect(question.getByText(/^Підписаний файл є лише на цій сторінці/)).toBeInTheDocument();
        await user.click(question.getByRole("button", { name: "Скасувати" }));
        await waitFor(() => expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument());

        await user.click(screen.getByRole("button", { name: "Завантажити підписаний файл" }));
        expect(downloads).toHaveLength(1);
        expect(asksBeforeClosing()).toBe(false);
        await user.click(screen.getByRole("link", { name: "Ввести код запрошення" }));
        expect(await navigatedTo()).toBe("/sign");
    });

    it("leads whoever signs files in the cabinet to its own tool", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        renderPage(<SignFilePage />, { user: makeUser() });

        expect(await navigatedTo()).toBe("/signing");
    });

    // Neither the profile nor a limit is asked for: the server would refuse the copy (review R3-E04).
    it("signs by the addresses of the signed-in people for an account without the tool, and offers it no copy", async () => {
        mockApi("get", "/api/v1/external-signing/info", about);
        const { user } = renderPage(<SignFilePage />, { user: makeUser({ permissions: [] }) });

        expect(await screen.findByRole("heading", { level: 1, name: "Підписання файлу без входу" })).toBeInTheDocument();
        expect(asked[0]).toBeUndefined();
        expect(screen.queryByRole("group", { name: "РНОКПП" })).not.toBeInTheDocument();
        pick("Перетягніть файли або натисніть, щоб обрати", new File(["text"], "letter.txt"));
        await user.click(await screen.findByRole("button", { name: "Далі" }));
        expect(screen.queryByRole("checkbox", { name: /Зберегти копію/ })).not.toBeInTheDocument();
    });

    it("says that the signing is off and leads to the sign-in", async () => {
        mockApi("get", "/api/v1/external-signing/info", { ...about, publicSigning: false, externalSigning: false });
        renderPage(<SignFilePage />, { user: null });

        expect(await screen.findByText("Підписання без входу вимкнено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До сторінки входу" })).toHaveAttribute("href", "/");
        expect(screen.queryByRole("link", { name: "Ввести код запрошення" })).not.toBeInTheDocument();
    });
});
