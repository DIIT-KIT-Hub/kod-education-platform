import { screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { forgetPasskeys, mockPasskeys } from "@/test/passkeys";
import { mockApi, problem } from "@/test/server";
import { navigatedTo, renderPage } from "@/test/render";
import { LoginPage } from "./LoginPage";

/**
 * Renders the sign-in page for a visitor.
 * @param url The address (with a return address).
 * @param providers The organizations' own sign-in providers.
 * @param publicSigning Whether anybody may sign a file of their own here.
 * @returns The rendered page.
 */
function renderLogin(url = "/account/login", providers: readonly Schemas["SsoProviderDto"][] = [], publicSigning = true) {
    mockApi("get", "/api/v1/auth/sso/providers", [...providers]);
    mockApi("get", "/api/v1/external-signing/info", {
        siteUrl: "https://odc.example",
        senderDomain: null,
        externalSigning: false,
        publicSigning,
    });
    return renderPage(<LoginPage />, { path: "/account/login", url, user: null });
}

afterEach(forgetPasskeys);

describe("LoginPage", () => {
    it("leads to the signing of one's own file, unless the operator switched it off", async () => {
        const { unmount } = renderLogin();
        expect(screen.getByRole("link", { name: "Підписати файл без входу" })).toHaveAttribute("href", "/sign-file");
        unmount();

        renderLogin("/account/login", [], false);
        await waitFor(() => expect(screen.queryByRole("link", { name: "Підписати файл без входу" })).not.toBeInTheDocument());
        expect(screen.getByRole("link", { name: "Як упізнати справжній лист кабінету" })).toBeInTheDocument();
    });

    it("offers a passkey only in a browser that knows them", async () => {
        renderLogin();

        expect(await screen.findByRole("button", { name: "Продовжити" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Увійти з ключем доступу" })).not.toBeInTheDocument();
    });

    it("signs in with a passkey at once and returns to the wanted page", async () => {
        mockPasskeys();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser()));
        mockApi("post", "/api/v1/auth/login/passkey/options", { options: JSON.stringify({ challenge: "AQ" }) });
        const calls = mockApi("post", "/api/v1/auth/login/passkey");
        const { user } = renderLogin("/account/login?returnUrl=%2Fdocuments");

        await user.click(await screen.findByRole("checkbox"));
        await user.click(screen.getByRole("button", { name: "Увійти з ключем доступу" }));

        expect(await navigatedTo()).toBe("/documents");
        expect(calls[0]?.body).toMatchObject({ rememberMe: true });
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("explains a passkey the person did not confirm and stays on the page", async () => {
        mockPasskeys({ get: () => Promise.reject(new DOMException("", "NotAllowedError")) });
        mockApi("post", "/api/v1/auth/login/passkey/options", { options: JSON.stringify({ challenge: "AQ" }) });
        const calls = mockApi("post", "/api/v1/auth/login/passkey");
        const { user } = renderLogin();

        await user.click(await screen.findByRole("button", { name: "Увійти з ключем доступу" }));

        expect(await screen.findByText(/Вхід із ключем доступу не завершено/)).toBeInTheDocument();
        expect(calls).toHaveLength(0);
        expect(screen.getByRole("button", { name: "Продовжити" })).toBeEnabled();
    });

    it("asks for the e-mail and the password before calling the server", async () => {
        const calls = mockApi("post", "/api/v1/auth/login", { next: "TwoFactor" });
        const { user } = renderLogin();

        await user.click(await screen.findByRole("button", { name: "Продовжити" }));

        expect(await screen.findByText("Вкажіть електронну пошту.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть пароль.")).toBeInTheDocument();
        expect(calls).toHaveLength(0);
    });

    it("rejects an address that is not an e-mail", async () => {
        const { user } = renderLogin();

        await user.type(await screen.findByLabelText("Електронна пошта"), "not-an-email");
        await user.type(screen.getByLabelText("Пароль"), "secret");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await screen.findByText("Вкажіть повну адресу, наприклад name@example.com.")).toBeInTheDocument();
    });

    it("sends the credentials with the antiforgery token and opens the second factor step", async () => {
        const calls = mockApi("post", "/api/v1/auth/login", { next: "TwoFactor" });
        const { user } = renderLogin("/account/login?returnUrl=%2Fdocuments");

        await user.type(await screen.findByLabelText("Електронна пошта"), "  admin@odc.local ");
        await user.type(screen.getByLabelText("Пароль"), "Correct-horse-1");
        await user.click(screen.getByRole("checkbox"));
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await navigatedTo()).toBe("/account/login-2fa?returnUrl=%2Fdocuments&rememberMe=1");
        expect(calls).toHaveLength(1);
        expect(calls[0]?.body).toEqual({ email: "admin@odc.local", password: "Correct-horse-1", rememberMe: true });
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("leads a user without an authenticator to the enrolment", async () => {
        mockApi("post", "/api/v1/auth/login", { next: "Setup" });
        const { user } = renderLogin();

        await user.type(await screen.findByLabelText("Електронна пошта"), "new@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "Correct-horse-1");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await navigatedTo()).toBe("/account/setup-authenticator");
    });

    it("forgets the key and the pending sign-in of an earlier attempt after a right password", async () => {
        mockApi("post", "/api/v1/auth/login", { next: "Setup" });
        const { user, queryClient } = renderLogin();
        queryClient.setQueryData(["auth", "pending"], { twoFactorEnabled: false });
        queryClient.setQueryData(["auth", "authenticator"], { sharedKey: "OLD" });

        await user.type(await screen.findByLabelText("Електронна пошта"), "new@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "Correct-horse-1");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await navigatedTo()).toBe("/account/setup-authenticator");
        expect(queryClient.getQueryData(["auth", "pending"])).toBeUndefined();
        expect(queryClient.getQueryData(["auth", "authenticator"])).toBeUndefined();
    });

    it("ignores a return address that leads to another site", async () => {
        mockApi("post", "/api/v1/auth/login", { next: "TwoFactor" });
        const { user } = renderLogin("/account/login?returnUrl=https%3A%2F%2Fevil.example%2F");

        await user.type(await screen.findByLabelText("Електронна пошта"), "admin@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "Correct-horse-1");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await navigatedTo()).toBe("/account/login-2fa");
    });

    it("shows the server's message for wrong credentials and stays on the page", async () => {
        mockApi("post", "/api/v1/auth/login", () => problem(400, "invalid_credentials", "Невірна пошта або пароль."));
        const { user } = renderLogin();

        await user.type(await screen.findByLabelText("Електронна пошта"), "admin@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "wrong");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await screen.findByText("Невірна пошта або пароль.")).toBeInTheDocument();
        expect(screen.queryByTestId("location")).not.toBeInTheDocument();
    });

    it("opens the lockout page when the account is locked", async () => {
        mockApi("post", "/api/v1/auth/login", () => problem(423, "locked_out", "Обліковий запис тимчасово заблоковано."));
        const { user } = renderLogin();

        await user.type(await screen.findByLabelText("Електронна пошта"), "admin@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "wrong");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await navigatedTo()).toBe("/account/lockout");
    });

    it("says the server cannot be reached when the request fails", async () => {
        mockApi("post", "/api/v1/auth/login", () => Response.error());
        const { user } = renderLogin();

        await user.type(await screen.findByLabelText("Електронна пошта"), "admin@odc.local");
        await user.type(screen.getByLabelText("Пароль"), "Correct-horse-1");
        await user.click(screen.getByRole("button", { name: "Продовжити" }));

        expect(await screen.findByText(/Не вдалося зв'язатися з сервером/)).toBeInTheDocument();
    });

    it("leads to the provider of the organization with the wanted page and the choice to stay signed in", async () => {
        const assign = vi.spyOn(window.location, "assign").mockImplementation(() => undefined);
        const calls = mockApi("post", "/api/v1/auth/sso/{id}/start", { authorizationUrl: "https://login.idp.example/authorize?state=1" });
        const { user } = renderLogin("/account/login?returnUrl=%2Fdocuments", [{ id: "p-1", name: "Компанія" }]);

        await user.click(await screen.findByRole("checkbox"));
        await user.click(await screen.findByRole("button", { name: "Увійти через «Компанія»" }));

        await waitFor(() => expect(assign).toHaveBeenCalledWith("https://login.idp.example/authorize?state=1"));
        expect(calls[0]?.path).toBe("/api/v1/auth/sso/p-1/start");
        expect(calls[0]?.body).toEqual({ returnUrl: "/documents", rememberMe: true });
        assign.mockRestore();
    });

    it("says that the provider does not answer and lets the person sign in otherwise", async () => {
        mockApi("post", "/api/v1/auth/sso/{id}/start", () => problem(503, "sso_unavailable", "Провайдер входу зараз не відповідає."));
        const { user } = renderLogin("/account/login", [{ id: "p-1", name: "Компанія" }]);

        await user.click(await screen.findByRole("button", { name: "Увійти через «Компанія»" }));

        expect(await screen.findByText(/Провайдер входу зараз не відповідає/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Продовжити" })).toBeEnabled();
    });

    it.each([
        ["sso_failed", /Спробуйте ще раз або увійдіть із паролем/],
        ["sso_no_account", /немає облікового запису в КОД/],
        ["sso_unavailable", /зараз не відповідає/],
    ])("explains the refusal %s", async (code, text) => {
        renderLogin(`/account/login?sso=${code}`);

        expect(await screen.findByRole("alert")).toHaveTextContent(text);
    });

    it("shows nothing of an unknown code in the address", async () => {
        renderLogin("/account/login?sso=anything");

        expect(await screen.findByRole("button", { name: "Продовжити" })).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("links to the account activation, for a new account and a reset password alike", async () => {
        renderLogin();

        expect(await screen.findByText("Вперше в КОД або пароль скинуто?")).toBeInTheDocument();
        expect(await screen.findByRole("link", { name: /Активувати/ })).toHaveAttribute("href", "/account/activate");
    });
});
