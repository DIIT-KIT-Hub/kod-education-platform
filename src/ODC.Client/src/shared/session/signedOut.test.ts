import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { disconnectLive } from "@/shared/realtime/fakeLive";
import { setTheme } from "@/shared/lib/preferences";
import { confirm } from "@/shared/ui/ConfirmHost";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { authContextQuery } from "./session";
import { endedSignInHandler, forgetLocally, longestContextWait } from "./signedOut";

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
    vi.useRealTimers();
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

    it("waits three seconds at most for a server that says nothing", async () => {
        vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
        const queryClient = signedIn();
        mockApi("get", "/api/v1/auth/context", () => new Promise<Response>(() => undefined));
        const goTo = vi.fn(() => Promise.resolve());

        endedSignInHandler({ queryClient, signInAddress: () => "/account/login", goTo })();
        await vi.advanceTimersByTimeAsync(longestContextWait - 1);
        expect(goTo).not.toHaveBeenCalled();
        await vi.advanceTimersByTimeAsync(1);

        expect(goTo).toHaveBeenCalledExactlyOnceWith("/account/login");
    });

    it("keeps the theme through every answer that empties the storage, the context's too", async () => {
        const queryClient = signedIn();
        setTheme("dark");
        mockApi("get", "/api/v1/auth/context", () => {
            window.localStorage.clear();
            return Response.json(makeAuthContext(null));
        });
        const goTo = vi.fn(() => Promise.resolve());

        endedSignInHandler({ queryClient, signInAddress: () => "/account/login", goTo })();

        await vi.waitFor(() => expect(goTo).toHaveBeenCalledOnce());
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");
    });

    it("handles the end of the next sign-in too", async () => {
        const queryClient = signedIn();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const goTo = vi.fn(() => Promise.resolve());
        const handle = endedSignInHandler({ queryClient, signInAddress: () => "/account/login", goTo });
        handle();
        await vi.waitFor(() => expect(goTo).toHaveBeenCalledTimes(1));
        await new Promise((resolve) => setTimeout(resolve, 0));

        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        handle();

        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
        await vi.waitFor(() => expect(goTo).toHaveBeenCalledTimes(2));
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
