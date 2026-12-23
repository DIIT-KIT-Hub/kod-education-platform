import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { disconnectLive } from "@/shared/realtime/fakeLive";
import { setTheme } from "@/shared/lib/preferences";
import { confirm } from "@/shared/ui/ConfirmHost";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { authContextQuery } from "./session";
import { endedSignInHandler, forgetLocally } from "./signedOut";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * A cache of a signed-in person with something loaded for them.
 * @returns The query client.
 */
function signedIn() {
    const queryClient = createTestQueryClient();
    queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
    queryClient.setQueryData(["chats", "list"], []);
    return queryClient;
}

beforeEach(() => {
    disconnectLive.mockClear();
});

afterEach(() => {
    window.localStorage.clear();
    document.documentElement.removeAttribute("data-theme");
});

describe("forgetLocally", () => {
    it("takes the person, their data, their colours and an open question off the page, and keeps the theme", async () => {
        const queryClient = signedIn();
        setTheme("dark");
        window.localStorage.clear();
        const answer = confirm({ title: "Видалити?", confirmText: "Видалити" });

        forgetLocally(queryClient);

        await expect(answer).resolves.toBe(false);
        expect(disconnectLive).toHaveBeenCalledOnce();
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
        expect(queryClient.getQueryData(authContextQuery.queryKey)).toMatchObject({ user: null, organization: null, organizations: [] });
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
        expect(window.localStorage.getItem("odc-colors")).toBeNull();
    });
});

describe("endedSignInHandler", () => {
    it("forgets the person at once, loads the visitor's context and opens the sign-in page, once for a burst", async () => {
        const queryClient = signedIn();
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const goTo = vi.fn(() => Promise.resolve());
        const handle = endedSignInHandler({ queryClient, signInAddress: () => "/account/login?returnUrl=%2Fnews", goTo });

        handle();
        handle();

        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
        await vi.waitFor(() => expect(goTo).toHaveBeenCalledExactlyOnceWith("/account/login?returnUrl=%2Fnews"));
        expect(calls).toHaveLength(1);
    });

    it("opens the sign-in page even when the context cannot be loaded", async () => {
        const queryClient = signedIn();
        mockApi("get", "/api/v1/auth/context", () => problem(503, "unavailable"));
        const goTo = vi.fn(() => Promise.resolve());

        endedSignInHandler({ queryClient, signInAddress: () => "/account/login", goTo })();

        await vi.waitFor(() => expect(goTo).toHaveBeenCalledExactlyOnceWith("/account/login"));
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
    });

    it("does nothing but keep the theme on a late answer about a person already forgotten", () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(null));
        const goTo = vi.fn(() => Promise.resolve());
        setTheme("dark");
        window.localStorage.clear();

        endedSignInHandler({ queryClient, signInAddress: () => "/account/login", goTo })();

        expect(goTo).not.toHaveBeenCalled();
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
    });
});
