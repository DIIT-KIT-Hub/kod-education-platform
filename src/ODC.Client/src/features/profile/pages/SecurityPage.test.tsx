import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { newRecoveryCodesPath } from "@/features/profile/lib/newRecoveryCodes";
import { NewRecoveryCodesPage } from "./NewRecoveryCodesPage";
import { SecurityPage } from "./SecurityPage";

/**
 * The profile as the server returns it.
 * @param overrides Changed fields.
 * @returns The profile.
 */
function makeProfile(overrides: Partial<Schemas["ProfileDto"]> = {}): Schemas["ProfileDto"] {
    return {
        id: "user-1",
        fullName: "Шевченко Тарас",
        lastName: "Шевченко",
        firstName: "Тарас",
        middleName: null,
        email: "taras@example.com",
        phoneNumber: null,
        positions: [],
        modules: [],
        permissions: [],
        twoFactorEnabled: true,
        recoveryCodesLeft: 3,
        createdAt: "2026-01-10T08:00:00Z",
        lastSignInAt: null,
        language: null,
        photoId: null,
        canEditPersonalData: false,
        taxNumber: null,
        taxNumberConfirmed: false,
        canEditTaxNumber: false,
        emailConfirmed: true,
        ...overrides,
    };
}

/**
 * Renders the security page.
 * @param profile The profile.
 * @param links The providers the person signs in through.
 * @param user The person.
 * @param sessions The active sessions.
 * @returns The rendered page.
 */
function renderSecurity(
    profile: Schemas["ProfileDto"] = makeProfile(),
    links: Schemas["SignInLinkDto"][] = [],
    user = makeUser(),
    sessions: Schemas["ActiveSessionDto"][] = [],
) {
    mockApi("get", "/api/v1/profile", profile);
    mockApi("get", "/api/v1/profile/passkeys", []);
    mockApi("get", "/api/v1/profile/sessions", sessions);
    mockApi("get", "/api/v1/profile/sign-in-links", links);
    return renderPage(<SecurityPage />, {
        path: "/profile/security",
        user,
        // New recovery codes are shown on a page of their own.
        routes: [{ path: newRecoveryCodesPath, element: <NewRecoveryCodesPage /> }],
    });
}

/**
 * Confirms the open confirmation dialog.
 * @param page The rendered page.
 * @param title The dialog title.
 * @param action The confirm button text.
 */
async function confirmDialog(page: ReturnType<typeof renderSecurity>, title: string, action: string) {
    const dialog = (await screen.findByRole("heading", { name: title })).closest("dialog") as HTMLElement;
    await page.user.click(within(dialog).getAllByRole("button", { name: action }).at(-1) as HTMLElement);
}

/**
 * Opens the form of new recovery codes.
 * @param page The rendered page.
 * @returns The field of the authenticator code.
 */
async function openCodesForm(page: ReturnType<typeof renderSecurity>): Promise<HTMLElement> {
    await page.user.click(await screen.findByRole("button", { name: "Створити нові коди" }));
    return screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" });
}

/**
 * The codes the page of new recovery codes shows.
 * @returns The codes in their order.
 */
function shownCodes(): (string | null)[] {
    return within(screen.getByRole("main"))
        .getAllByRole("listitem")
        .map((item) => item.textContent);
}

/** The answer to the proof of the former second factor. */
const draft: Schemas["AuthenticatorDraftDto"] = {
    token: "draft-token",
    expiresAt: "2026-12-23T10:15:00Z",
    setup: { sharedKey: "JBSWY3DPEHPK3PXP", formattedKey: "jbsw y3dp ehpk 3pxp", qrCodeSvg: '<svg xmlns="http://www.w3.org/2000/svg"/>' },
};

/**
 * Opens the replacement of the authenticator and proves the former one.
 * @param page The rendered page.
 * @param code The code of the former authenticator or a recovery code.
 */
async function proveFormer(page: ReturnType<typeof renderSecurity>, code: string): Promise<void> {
    await page.user.click(await screen.findByRole("button", { name: "Замінити автентифікатор" }));
    await page.user.type(screen.getByLabelText("Код із попереднього автентифікатора або резервний код"), code);
    await page.user.click(screen.getByRole("button", { name: "Продовжити" }));
}

describe("SecurityPage: the password", () => {
    const links = [{ provider: "p-1", name: "Каталог компанії", isDirectory: true }];

    it("sends whoever signs in with a directory to change it there", async () => {
        renderSecurity(makeProfile(), links, makeUser({ permissions: [] }));

        expect(await screen.findByText(/Ви входите з паролем каталогу «Каталог компанії»/)).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Змінити пароль" })).not.toBeInTheDocument();
    });

    it("leaves an administrator of the platform the cabinet's own password", async () => {
        renderSecurity(makeProfile(), links);

        expect(await screen.findByText("Каталог компанії")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Змінити пароль" })).toBeInTheDocument();
    });
});

describe("SecurityPage: a new authenticator (audit AUTH-01)", () => {
    it("connects the new one after a recovery code and shows the new recovery codes once, on a page of their own", async () => {
        const proofs = mockApi("post", "/api/v1/profile/authenticator", draft);
        const replaced = mockApi("put", "/api/v1/profile/authenticator", { codes: ["AAAA-1111-22222", "BBBB-3333-44444"] });
        const page = renderSecurity();

        await proveFormer(page, "GGGG-5555-66666");
        expect(await screen.findByRole("img", { name: "QR-код для автентифікатора" })).toBeInTheDocument();
        expect(screen.getByText("jbsw y3dp ehpk 3pxp")).toBeInTheDocument();
        await page.user.type(screen.getByLabelText("Код із нового застосунку"), "123456");
        await page.user.click(screen.getByRole("button", { name: "Підключити новий автентифікатор" }));

        expect(await screen.findByRole("heading", { name: "Нові резервні коди" })).toBeInTheDocument();
        expect(shownCodes()).toEqual(["AAAA-1111-22222", "BBBB-3333-44444"]);
        expect(page.router.state.location.pathname).toBe(newRecoveryCodesPath);
        expect(proofs[0]?.body).toEqual({ code: "GGGG-5555-66666" });
        expect(replaced[0]?.body).toEqual({ token: "draft-token", code: "123456" });
        // Nothing of the security page stands beside the codes (review R6-C05).
        expect(screen.queryByRole("img", { name: "QR-код для автентифікатора" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Замінити автентифікатор" })).not.toBeInTheDocument();
    });

    it("takes a refused code away and waits for another at both steps", async () => {
        let proved = false;
        mockApi("post", "/api/v1/profile/authenticator", () => (proved ? json(draft) : problem(400, "code_invalid", "Код неправильний.")));
        const replaced = mockApi("put", "/api/v1/profile/authenticator", () => problem(400, "code_invalid", "Новий код неправильний."));
        const page = renderSecurity();

        await proveFormer(page, "000000");
        expect(await screen.findByText("Код неправильний.")).toBeInTheDocument();
        const former = screen.getByLabelText("Код із попереднього автентифікатора або резервний код");
        expect(former).toHaveValue("");
        proved = true;
        await page.user.type(former, "123456");
        await page.user.click(screen.getByRole("button", { name: "Продовжити" }));

        const next = await screen.findByLabelText("Код із нового застосунку");
        await page.user.type(next, "000000");
        await page.user.click(screen.getByRole("button", { name: "Підключити новий автентифікатор" }));
        expect(await screen.findByText("Новий код неправильний.")).toBeInTheDocument();
        expect(next).toHaveValue("");
        expect(replaced).toHaveLength(1);
    });

    it("begins anew when the key came out of date", async () => {
        mockApi("post", "/api/v1/profile/authenticator", draft);
        mockApi("put", "/api/v1/profile/authenticator", () => problem(409, "authenticator_draft_expired", "Почніть заміну спочатку."));
        const page = renderSecurity();

        await proveFormer(page, "123456");
        await page.user.type(await screen.findByLabelText("Код із нового застосунку"), "654321");
        await page.user.click(screen.getByRole("button", { name: "Підключити новий автентифікатор" }));

        expect(await screen.findByText("Почніть заміну спочатку.")).toBeInTheDocument();
        expect(screen.getByLabelText("Код із попереднього автентифікатора або резервний код")).toBeInTheDocument();
    });

    it("puts the form away on request and asks for a code before calling the server", async () => {
        const proofs = mockApi("post", "/api/v1/profile/authenticator", draft);
        const page = renderSecurity();

        await page.user.click(await screen.findByRole("button", { name: "Замінити автентифікатор" }));
        await page.user.click(screen.getByRole("button", { name: "Продовжити" }));
        expect(await screen.findByText("Введіть код із застосунку або резервний код.")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скасувати" }));

        expect(screen.getByRole("button", { name: "Замінити автентифікатор" })).toHaveFocus();
        expect(proofs).toHaveLength(0);
    });
});

describe("SecurityPage", () => {
    it("shows the 2FA state, the recovery codes left and the password link", async () => {
        renderSecurity();

        expect(await screen.findByText("Увімкнено")).toBeInTheDocument();
        expect(screen.getByText("3")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Змінити пароль" })).toHaveAttribute("href", "/account/change-password");
    });

    it("warns that 2FA is not set up and offers no new codes then", async () => {
        renderSecurity(makeProfile({ twoFactorEnabled: false }));

        expect(await screen.findByText("Не налаштовано")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Створити нові коди" })).not.toBeInTheDocument();
    });

    it("asks for the authenticator code only once new codes are wanted, and puts the form away on request", async () => {
        const page = renderSecurity();

        await screen.findByRole("button", { name: "Створити нові коди" });
        expect(screen.queryByRole("textbox", { name: "Код із застосунку-автентифікатора" })).not.toBeInTheDocument();
        const input = await openCodesForm(page);
        expect(input).toHaveFocus();
        await page.user.type(input, "12");

        await page.user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(screen.queryByRole("textbox", { name: "Код із застосунку-автентифікатора" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Створити нові коди" })).toHaveFocus();
        expect(await openCodesForm(page)).toHaveValue("");
    });

    it("asks for the six digits before generating new codes", async () => {
        const calls = mockApi("post", "/api/v1/profile/recovery-codes", { codes: [] });
        const page = renderSecurity();

        const input = await openCodesForm(page);
        await page.user.type(input, "123");
        await page.user.click(screen.getByRole("button", { name: "Створити нові коди" }));

        expect(await screen.findByText("Введіть 6 цифр із застосунку-автентифікатора.")).toBeInTheDocument();
        expect(input).toHaveAttribute("aria-invalid", "true");
        expect(calls).toHaveLength(0);
    });

    it("generates new codes after confirmation and shows them once, on a page of their own", async () => {
        const calls = mockApi("post", "/api/v1/profile/recovery-codes", { codes: ["AAAA-1111", "BBBB-2222"] });
        const page = renderSecurity();

        await page.user.type(await openCodesForm(page), "654321");
        await page.user.click(screen.getByRole("button", { name: "Створити нові коди" }));
        await confirmDialog(page, "Створити нові коди?", "Створити коди");

        expect(await screen.findByRole("heading", { name: "Нові резервні коди" })).toBeInTheDocument();
        expect(shownCodes()).toEqual(["AAAA-1111", "BBBB-2222"]);
        expect(screen.getByText("Збережіть нові коди зараз: вдруге їх не буде показано.")).toBeInTheDocument();
        expect(page.router.state.location.pathname).toBe(newRecoveryCodesPath);
        expect(calls[0]?.body).toEqual({ code: "654321" });
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        // Nothing of the security page stands beside the codes (review R6-C05).
        expect(screen.queryByRole("textbox", { name: "Код із застосунку-автентифікатора" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Створити нові коди" })).not.toBeInTheDocument();
    });

    it("reports a wrong code and clears it", async () => {
        mockApi("post", "/api/v1/profile/recovery-codes", () => problem(400, "validation", "Неправильний код."));
        const page = renderSecurity();

        const input = await openCodesForm(page);
        await page.user.type(input, "000000");
        await page.user.click(screen.getByRole("button", { name: "Створити нові коди" }));
        await confirmDialog(page, "Створити нові коди?", "Створити коди");

        expect(await screen.findByText("Неправильний код.")).toBeInTheDocument();
        await waitFor(() => expect(input).toHaveValue(""));
        expect(input).toHaveFocus();
    });

    it("signs out the other devices after confirmation", async () => {
        const calls = mockApi("post", "/api/v1/profile/sign-out-everywhere");
        const page = renderSecurity();

        await page.user.click(await screen.findByRole("button", { name: "Вийти на інших пристроях" }));
        await confirmDialog(page, "Вийти на всіх інших пристроях?", "Вийти на інших пристроях");

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(await screen.findByText("Сеанси на інших пристроях завершено")).toBeInTheDocument();
    });

    it("does not sign out earlier devices from a browser new to the account and says until when", async () => {
        const session = {
            isPersistent: false,
            userAgent: null,
            ipAddress: null,
            createdAt: "2026-12-23T08:00:00Z",
            lastActivityAt: "2026-12-23T09:00:00Z",
            expiresAt: "2026-12-23T10:00:00Z",
            absoluteExpiresAt: "2026-12-23T20:00:00Z",
            isDeviceBound: false,
        };
        renderSecurity(undefined, undefined, undefined, [
            { ...session, id: "s-1", isCurrent: true, canEnd: false, freshUntil: "2026-12-24T08:00:00Z" },
            { ...session, id: "s-2", isCurrent: false, canEnd: false, freshUntil: null },
        ]);

        expect(await screen.findByText(/на давніших пристроях можна буде після 24\.12\.2026, 10:00/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Вийти на інших пристроях" })).toBeDisabled();
    });

    it("does nothing when signing out elsewhere is cancelled", async () => {
        const calls = mockApi("post", "/api/v1/profile/sign-out-everywhere");
        const page = renderSecurity();

        await page.user.click(await screen.findByRole("button", { name: "Вийти на інших пристроях" }));
        await confirmDialog(page, "Вийти на всіх інших пристроях?", "Скасувати");

        expect(calls).toHaveLength(0);
    });
});
