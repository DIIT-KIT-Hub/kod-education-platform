import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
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
        await user.click(screen.getByRole("button", { name: "Перейти до кабінету" }));
        expect(await screen.findByText("document page")).toBeInTheDocument();
    });

    it("opens the cabinet by default after the codes", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", key);
        mockApi("post", "/api/v1/auth/login/authenticator", { codes: ["CCCC-3333"] });
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser()));
        const { user } = renderSetup();

        await user.type(await screen.findByLabelText("Код із застосунку"), "654321");

        await user.click(await screen.findByRole("button", { name: "Перейти до кабінету" }));
        expect(await navigatedTo()).toBe("/");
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

    it("asks for the e-mailed code first after an administrator's reset (audit AUTH-02)", async () => {
        let proved = false;
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", () =>
            proved ? json(key) : problem(403, "email_code_required", "Спершу введіть код із листа."),
        );
        const sent = mockApi("post", "/api/v1/auth/login/authenticator/email-code", { token: "t-1", expiresAt: "2026-12-23T10:10:00Z" });
        const checked = mockApi("post", "/api/v1/auth/login/authenticator/email-code/confirmation", (request) => {
            proved = (request.body as { code: string }).code === "123456";
            return proved ? new Response(null, { status: 204 }) : problem(400, "email_code_invalid", "Код із листа неправильний.");
        });
        const { user } = renderSetup();

        expect(await screen.findByRole("heading", { level: 1, name: "Підтвердьте, що це Ви" })).toBeInTheDocument();
        expect(screen.queryByLabelText("Код із застосунку")).not.toBeInTheDocument();
        // The refusal is the step itself, not a failed load.
        expect(screen.queryByText("Спершу введіть код із листа.")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Надіслати код" }));
        const field = await screen.findByLabelText("Код із листа");
        await user.type(field, "000000");
        await user.click(screen.getByRole("button", { name: "Підтвердити код" }));
        expect(await screen.findByText("Код із листа неправильний.")).toBeInTheDocument();
        expect(field).toHaveValue("");

        await user.type(field, "123 456");
        await user.click(screen.getByRole("button", { name: "Підтвердити код" }));

        expect(await screen.findByLabelText("Код із застосунку")).toBeInTheDocument();
        expect(sent.map((call) => call.body)).toEqual([{ previousToken: null }]);
        expect(checked.at(-1)?.body).toEqual({ token: "t-1", code: "123456" });
    });

    it("asks for a new code when the e-mailed one came out of date", async () => {
        mockApi("get", "/api/v1/auth/login/pending", { twoFactorEnabled: false });
        mockApi("get", "/api/v1/auth/login/authenticator", () => problem(403, "email_code_required"));
        mockApi("post", "/api/v1/auth/login/authenticator/email-code", { token: "t-1", expiresAt: "2026-12-23T10:10:00Z" });
        mockApi("post", "/api/v1/auth/login/authenticator/email-code/confirmation", () =>
            problem(400, "email_confirmation_invalid", "Код більше не діє."),
        );
        const { user } = renderSetup();

        await user.click(await screen.findByRole("button", { name: "Надіслати код" }));
        await user.type(await screen.findByLabelText("Код із листа"), "123456");
        await user.click(screen.getByRole("button", { name: "Підтвердити код" }));

        expect(await screen.findByText("Код більше не діє.")).toBeInTheDocument();
        expect(screen.queryByLabelText("Код із листа")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Надіслати код" })).toBeInTheDocument();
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
