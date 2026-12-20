import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { SetupAuthenticatorPage } from "./SetupAuthenticatorPage";

/** The authenticator key the server returns. */
const key: Schemas["AuthenticatorSetupResponseDto"] = {
    sharedKey: "JBSWY3DPEHPK3PXP",
    formattedKey: "jbsw y3dp ehpk 3pxp",
    qrCodeSvg: '<svg xmlns="http://www.w3.org/2000/svg"/>',
};

/**
 * Renders the page of a sign-in that waits for a new authenticator.
 * @param url The opened address.
 * @returns The rendered page.
 */
function renderSetup(url = "/account/setup-authenticator") {
    return renderPage(<SetupAuthenticatorPage />, {
        path: "/account/setup-authenticator",
        url,
        user: null,
        routes: [{ path: "/documents/:id", element: <p>document page</p> }],
    });
}

describe("SetupAuthenticatorPage", () => {
    it("shows a placeholder while the pending sign-in is checked", () => {
        mockApi("get", "/api/v1/auth/login/pending", () => new Promise<Response>(() => undefined));
        renderSetup();

        expect(screen.queryByRole("heading", { name: "Захистіть вхід" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "До сторінки входу" })).not.toBeInTheDocument();
    });

    it("explains that sign-in must start again and offers the sign-in page", async () => {
        mockApi("get", "/api/v1/auth/login/pending", () => problem(401, "unauthorized", "Спочатку увійдіть з паролем."));
        renderSetup();

        expect(await screen.findByRole("heading", { name: "Захистіть вхід" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До сторінки входу" })).toHaveAttribute("href", "/account/login");
        expect(screen.queryByLabelText("Код із застосунку")).not.toBeInTheDocument();
    });

    it("shows the server's message when the key cannot be loaded", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", () => problem(401, "no_pending_sign_in", "Почніть вхід спочатку."));
        renderSetup();

        expect(await screen.findByRole("alert")).toHaveTextContent("Почніть вхід спочатку.");
        expect(screen.getByLabelText("Код із застосунку")).toBeInTheDocument();
    });

    it("links the authenticator, shows the recovery codes once and continues to the page the user wanted", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", key);
        const enroll = mockApi("post", "/api/v1/auth/login/authenticator", { codes: ["AAAA-1111", "BBBB-2222"] });
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser()));
        const { user } = renderSetup("/account/setup-authenticator?returnUrl=%2Fdocuments%2F7&rememberMe=1");

        await user.type(await screen.findByLabelText("Код із застосунку"), "123456");

        expect(await screen.findByRole("heading", { name: "Автентифікатор підключено" })).toBeInTheDocument();
        expect(enroll[0]?.body).toEqual({ code: "123456", rememberMe: true });
        expect(enroll[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        expect(screen.getByText("AAAA-1111")).toBeInTheDocument();
        expect(screen.getByText("BBBB-2222")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Перейти до кабінету" })).toHaveAttribute("href", "/documents/7");
    });

    it("opens the cabinet by default after the codes", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", key);
        mockApi("post", "/api/v1/auth/login/authenticator", { codes: ["CCCC-3333"] });
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser()));
        const { user } = renderSetup();

        await user.type(await screen.findByLabelText("Код із застосунку"), "654321");

        await waitFor(() => expect(screen.getByRole("link", { name: "Перейти до кабінету" })).toHaveAttribute("href", "/"));
    });

    it("stays on the step with the server's message for a wrong code", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", key);
        mockApi("post", "/api/v1/auth/login/authenticator", () => problem(400, "invalid_code", "Невірний код підтвердження."));
        const { user } = renderSetup();

        await user.type(await screen.findByLabelText("Код із застосунку"), "000000");

        expect(await screen.findByText("Невірний код підтвердження.")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Автентифікатор підключено" })).not.toBeInTheDocument();
    });

    it("opens the lockout page after too many wrong codes", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", key);
        mockApi("post", "/api/v1/auth/login/authenticator", () => problem(423, "locked_out", "Обліковий запис заблоковано."));
        const { user } = renderSetup();

        await user.type(await screen.findByLabelText("Код із застосунку"), "000000");

        await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent("/account/lockout"));
    });
});
