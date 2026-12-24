import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { setTheme } from "@/shared/lib/preferences";
import { disconnectLive } from "@/shared/realtime/fakeLive";
import { authContextQuery } from "@/shared/session/session";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { finishSignOut, signOut, unfinishedAccount, unfinishedSignOut, unfinishedSignOutPath } from "./signOut";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

beforeEach(() => {
    disconnectLive.mockClear();
});

afterEach(() => {
    window.localStorage.clear();
    document.documentElement.removeAttribute("data-theme");
});

/**
 * Mocks the server's sign-out, whose answer empties the browser's storage (`Clear-Site-Data`).
 * @returns The recorded calls.
 */
function mockLogout() {
    return mockApi("post", "/api/v1/auth/logout", () => {
        window.localStorage.clear();
        window.sessionStorage.clear();
        return new Response(null, { status: 204 });
    });
}

describe("signOut", () => {
    it("writes the theme of the browser back after the answer emptied the storage", async () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        setTheme("dark");
        mockLogout();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const navigate = vi.fn();

        await signOut(queryClient, navigate);

        expect(navigate).toHaveBeenCalledExactlyOnceWith("/account/login", { replace: true });
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
    });

    it("ends the live connection before the request, so nobody asks why the server closed it", async () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        let disconnected = 0;
        mockApi("post", "/api/v1/auth/logout", () => {
            disconnected = disconnectLive.mock.calls.length;
            return new Response(null, { status: 204 });
        });
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));

        await signOut(queryClient, vi.fn());

        expect(disconnected).toBe(1);
    });

    it("keeps nothing of the person when the server does not answer, and leads to the page that repeats it", async () => {
        const queryClient = createTestQueryClient();
        const user = makeUser();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(user));
        queryClient.setQueryData(["chats", "list"], []);
        mockApi("post", "/api/v1/auth/logout", () => problem(503, "unavailable"));
        const navigate = vi.fn();

        await signOut(queryClient, navigate);

        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
        expect(navigate).toHaveBeenCalledExactlyOnceWith(unfinishedSignOutPath, { replace: true, state: unfinishedSignOut(user.id) });
    });
});

describe("finishSignOut", () => {
    it("signs out the same account only", async () => {
        const queryClient = createTestQueryClient();
        const user = makeUser();
        const logout = mockLogout();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(user));

        expect(await finishSignOut(queryClient, "00000000-0000-7000-8000-0000000000ff")).toBe(true);
        expect(logout).toHaveLength(0);
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user?.id).toBe(user.id);

        setTheme("dark");
        expect(await finishSignOut(queryClient, user.id)).toBe(true);
        expect(logout).toHaveLength(1);
        // The answer emptied the storage of the browser, whose theme stays.
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
    });

    it("is not finished while the server refuses, and keeps nothing it loaded on the way", async () => {
        const queryClient = createTestQueryClient();
        const user = makeUser();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(user));
        const logout = mockApi("post", "/api/v1/auth/logout", () => problem(503, "unavailable"));

        expect(await finishSignOut(queryClient, user.id)).toBe(false);

        expect(logout).toHaveLength(1);
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
    });
});

describe("unfinishedAccount", () => {
    it("reads the account only from the mark of a sign-out", () => {
        expect(unfinishedAccount(unfinishedSignOut("u1"))).toBe("u1");
        expect(unfinishedAccount({ signOut: "unfinished" })).toBeNull();
        expect(unfinishedAccount({ signOut: "done", userId: "u1" })).toBeNull();
        expect(unfinishedAccount(null)).toBeNull();
    });
});
