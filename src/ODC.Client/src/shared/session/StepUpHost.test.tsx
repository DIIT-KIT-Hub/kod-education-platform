import { act, screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "@/shared/api/client";
import { fetchWithStepUp } from "@/shared/api/stepUp";
import { forgetPasskeys, mockPasskeys } from "@/test/passkeys";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";

/** The label of the code in the dialog; the field is on the page only while the dialog asks. */
const codeLabel = "Код із застосунку-автентифікатора";

/**
 * Mocks a server that blocks an account only after a confirmation with the code 123456 or a passkey.
 * @returns The recorded requests.
 */
function mockGuarded() {
    let confirmed = false;
    const changes = mockApi("put", "/api/v1/users/{id}/status", () =>
        confirmed ? new Response(null, { status: 204 }) : problem(403, "step_up_required", "Підтвердьте, що це Ви."),
    );
    const codes = mockApi("post", "/api/v1/auth/step-up", (request) => {
        confirmed = (request.body as { code: string }).code === "123456";
        return confirmed ? new Response(null, { status: 204 }) : problem(400, "code_invalid", "Код неправильний.");
    });
    mockApi("post", "/api/v1/auth/step-up/passkey/options", { options: JSON.stringify({ challenge: "AQID", allowCredentials: [] }) });
    const passkeys = mockApi("post", "/api/v1/auth/step-up/passkey", () => {
        confirmed = true;
        return new Response(null, { status: 204 });
    });
    return { changes, codes, passkeys };
}

/**
 * Sends the change that needs a confirmation.
 * @param id The account.
 * @returns The status of the final answer.
 */
async function block(id: string): Promise<number> {
    const { response } = await api.PUT("/api/v1/users/{id}/status", { params: { path: { id } }, body: { isActive: false } });
    return response.status;
}

/**
 * Sends the change while the page is on screen.
 * @param id The account.
 * @returns The status of the final answer, once there is one.
 */
function blockOnPage(id: string): Promise<number> {
    let answer: Promise<number> = Promise.resolve(0);
    act(() => {
        answer = block(id);
    });
    return answer;
}

/**
 * The open dialog.
 * @returns Queries inside it.
 */
async function dialog() {
    const field = await screen.findByLabelText(codeLabel);
    return within(field.closest("dialog") as HTMLElement);
}

afterEach(() => forgetPasskeys());

describe("StepUpHost", () => {
    it("asks for the code and sends the refused change again with its body", async () => {
        const { changes, codes } = mockGuarded();
        const { user } = renderPage(<p>page</p>);

        const answer = blockOnPage("u-1");
        const field = await screen.findByLabelText(codeLabel);
        await waitFor(() => expect(field).toHaveFocus());
        await user.type(screen.getByLabelText(codeLabel), "123456");

        await expect(answer).resolves.toBe(204);
        expect(codes.map((call) => call.body)).toEqual([{ code: "123456" }]);
        expect(changes.map((call) => call.body)).toEqual([{ isActive: false }, { isActive: false }]);
        expect(changes[1]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        await waitFor(() => expect(screen.queryByLabelText(codeLabel)).not.toBeInTheDocument());
    });

    it("keeps asking after a wrong code, in the emptied field", async () => {
        const { changes } = mockGuarded();
        const { user } = renderPage(<p>page</p>);

        const answer = blockOnPage("u-1");
        const field = await screen.findByLabelText(codeLabel);
        await user.type(field, "000000");

        expect(await screen.findByText("Код неправильний.")).toBeInTheDocument();
        expect(field).toHaveValue("");
        expect(field).toHaveFocus();
        expect(changes).toHaveLength(1);

        await user.type(field, "123456");
        await expect(answer).resolves.toBe(204);
    });

    it("leaves the refusal as the answer when the person declines", async () => {
        const { changes, codes } = mockGuarded();
        const { user } = renderPage(<p>page</p>);

        const answer = blockOnPage("u-1");
        await user.click((await dialog()).getByRole("button", { name: "Скасувати" }));

        await expect(answer).resolves.toBe(403);
        expect(changes).toHaveLength(1);
        expect(codes).toHaveLength(0);
    });

    it("asks once for changes refused together", async () => {
        const { changes, codes } = mockGuarded();
        const { user } = renderPage(<p>page</p>);

        const first = blockOnPage("u-1");
        const second = blockOnPage("u-2");
        await waitFor(() => expect(changes).toHaveLength(2));
        await user.type(await screen.findByLabelText(codeLabel), "123456");

        await expect(Promise.all([first, second])).resolves.toEqual([204, 204]);
        expect(codes).toHaveLength(1);
        expect(changes.map((call) => call.path).sort()).toEqual([
            "/api/v1/users/u-1/status",
            "/api/v1/users/u-1/status",
            "/api/v1/users/u-2/status",
            "/api/v1/users/u-2/status",
        ]);
    });

    it("sends a change again only once", async () => {
        const changes = mockApi("put", "/api/v1/users/{id}/status", () => problem(403, "step_up_required", "Підтвердьте, що це Ви."));
        mockApi("post", "/api/v1/auth/step-up");
        const { user } = renderPage(<p>page</p>);

        const answer = blockOnPage("u-1");
        await user.type(await screen.findByLabelText(codeLabel), "123456");

        await expect(answer).resolves.toBe(403);
        expect(changes).toHaveLength(2);
    });

    it("offers a passkey to whoever has one", async () => {
        mockPasskeys();
        mockApi("get", "/api/v1/profile/passkeys", [
            { id: "p-1", name: "Ноутбук", isSynced: false, createdAt: "2026-12-01T08:00:00Z", lastUsedAt: null },
        ]);
        const { changes, codes, passkeys } = mockGuarded();
        const { user } = renderPage(<p>page</p>);

        const answer = blockOnPage("u-1");
        await user.click(await screen.findByRole("button", { name: "Підтвердити ключем доступу" }));

        await expect(answer).resolves.toBe(204);
        expect(passkeys).toHaveLength(1);
        expect(codes).toHaveLength(0);
        expect(changes).toHaveLength(2);
    });

    it("asks nothing for another refusal, nor for the profile's own 400 of the same code", async () => {
        const changes = mockApi("put", "/api/v1/users/{id}/status", () => problem(403, "permission_required"));
        const profile = mockApi("patch", "/api/v1/profile", () => problem(400, "step_up_required"));
        renderPage(<p>page</p>);

        await expect(block("u-1")).resolves.toBe(403);
        const { response } = await api.PATCH("/api/v1/profile", {
            body: { lastName: "Шевченко", firstName: "Тарас", middleName: null, email: "t@example.com", phoneNumber: null },
        });

        expect(response.status).toBe(400);
        expect(screen.queryByLabelText(codeLabel)).not.toBeInTheDocument();
        expect([changes.length, profile.length]).toEqual([1, 1]);
    });
});

describe("fetchWithStepUp", () => {
    it("answers with the refusal when nothing on the page can ask", async () => {
        const { changes } = mockGuarded();

        const response = await fetchWithStepUp(
            new Request(new URL("/api/v1/users/u-1/status", window.location.origin), { method: "PUT", body: "{}" }),
        );

        expect(response.status).toBe(403);
        expect(changes).toHaveLength(1);
    });
});
