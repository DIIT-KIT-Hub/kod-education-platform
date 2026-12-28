import { act, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { unfinishedSignOut, unfinishedSignOutPath } from "@/features/auth/lib/signOut";
import { watchIdentity } from "@/shared/session/identity";
import { makeAuthContext, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { SignOutPage } from "./SignOutPage";

/** The history state of the page: the sign-out of the test's user. */
const state = unfinishedSignOut(makeUser().id);

afterEach(() => {
    vi.useRealTimers();
});

describe("SignOutPage", () => {
    it("repeats the sign-out on demand until the server confirms it", async () => {
        let up = false;
        let signedIn = true;
        mockApi("get", "/api/v1/auth/context", () =>
            up ? Response.json(makeAuthContext(signedIn ? makeUser() : null)) : problem(503, "unavailable", ""),
        );
        const logout = mockApi("post", "/api/v1/auth/logout", () => {
            signedIn = false;
            return new Response(null, { status: 204 });
        });
        const { user, router } = renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });

        await user.click(screen.getByRole("button", { name: "Повторити вихід" }));
        expect(await screen.findByRole("heading", { name: "Вихід не завершено" })).toBeInTheDocument();
        expect(router.state.location.pathname).toBe(unfinishedSignOutPath);

        up = true;
        await user.click(screen.getByRole("button", { name: "Повторити вихід" }));

        expect(await navigatedTo()).toBe("/account/login");
        expect(logout).toHaveLength(1);
    });

    it("tells the person to close the other tabs, which still show the cabinet's data (review R6-D06)", async () => {
        renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });

        expect(
            await screen.findByText(/інші вкладки кабінету ще показують їх: закрийте їх\. Цю вкладку не закривайте/),
        ).toBeInTheDocument();
    });

    it("finishes on its own when the connection comes back", async () => {
        // The sign-in ended meanwhile (it expired): there is nothing left to end.
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const logout = mockApi("post", "/api/v1/auth/logout", 204);
        renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });

        act(() => void window.dispatchEvent(new Event("online")));

        expect(await navigatedTo()).toBe("/account/login");
        expect(logout).toHaveLength(0);
    });

    it("repeats the sign-out by itself every fifteen seconds", async () => {
        vi.useFakeTimers({ toFake: ["setInterval", "clearInterval"] });
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });
        await act(() => vi.advanceTimersByTimeAsync(14_000));
        expect(calls).toHaveLength(0);

        act(() => void vi.advanceTimersByTime(1000));
        vi.useRealTimers();

        expect(await navigatedTo()).toBe("/account/login");
        expect(calls).toHaveLength(1);
    });

    it("is not loaded anew because the sign-in it has to end still stands", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser()));
        const { queryClient } = renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });
        const leave = vi.fn();
        const stop = watchIdentity(queryClient, leave);

        document.dispatchEvent(new Event("visibilitychange"));
        await new Promise((resolve) => setTimeout(resolve, 150));
        stop();

        expect(calls).toHaveLength(0);
        expect(leave).not.toHaveBeenCalled();
        expect(screen.getByRole("heading", { name: "Вихід не завершено" })).toBeInTheDocument();
    });

    it("leaves the sign-in of somebody else who signed in meanwhile", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser({ id: "00000000-0000-7000-8000-0000000000ff" })));
        const logout = mockApi("post", "/api/v1/auth/logout", 204);
        renderPage(<SignOutPage />, { path: unfinishedSignOutPath, state, user: null });

        act(() => void window.dispatchEvent(new Event("online")));

        expect(await navigatedTo()).toBe("/account/login");
        expect(logout).toHaveLength(0);
    });

    it("signs nobody out by a mere link to its address", async () => {
        const logout = mockApi("post", "/api/v1/auth/logout", 204);
        renderPage(<SignOutPage />, { path: unfinishedSignOutPath });

        expect(await navigatedTo()).toBe("/");
        expect(logout).toHaveLength(0);
    });
});
