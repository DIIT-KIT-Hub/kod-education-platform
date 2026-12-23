import { afterEach, describe, expect, it, vi } from "vitest";
import { setTheme } from "@/shared/lib/preferences";
import { authContextQuery } from "@/shared/session/session";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi } from "@/test/server";
import { finishSignOut, signOut, unfinishedAccount, unfinishedSignOut } from "./signOut";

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

        expect(await finishSignOut(queryClient, user.id)).toBe(true);
        expect(logout).toHaveLength(1);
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
