import { renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "@/shared/api/client";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { identityCheckInterval, messageCheckInterval, usePageHold, watchIdentity } from "./identity";
import { authContextQuery, reloadAuthContext } from "./session";
import { sessionChannel } from "./sessionWatch";
import { forgetLocally } from "./signedOut";

/** The account of the page and another one. */
const own = makeUser();
const other = makeUser({ id: "00000000-0000-7000-8000-0000000000ff" });

/** Another tab of the browser and what it heard. */
let tab: BroadcastChannel;
let heard: unknown[] = [];
let stop: () => void = () => undefined;

/**
 * Watches a page.
 * @param user The person of its context; undefined before the context loaded.
 * @returns The query client and the recorded departures.
 */
function watch(user?: typeof own | null) {
    const queryClient = createTestQueryClient();
    if (user !== undefined) {
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(user));
        queryClient.setQueryData(["chats", "list"], []);
    }

    const leave = vi.fn();
    stop = watchIdentity(queryClient, leave);
    return { queryClient, leave };
}

/**
 * Gives messages, answers and the pause before a departure the time to arrive.
 */
async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve, 150));
}

/**
 * Lets the faked time pass in short steps, so that messages and answers arrive in between.
 * @param milliseconds How long.
 */
async function pass(milliseconds: number): Promise<void> {
    const step = 50;
    for (let left = milliseconds; left > 0; left -= step) {
        await vi.advanceTimersByTimeAsync(Math.min(step, left));
        await new Promise<void>((resolve) => setImmediate(resolve));
        await new Promise<void>((resolve) => setImmediate(resolve));
    }
}

/**
 * Gives messages and answers the real time to arrive while the faked time stands still.
 */
async function arrive(): Promise<void> {
    const until = performance.now() + 200;
    while (performance.now() < until) {
        await new Promise<void>((resolve) => setImmediate(resolve));
    }
}

/**
 * Shows the page again after another tab.
 */
function show(): void {
    document.dispatchEvent(new Event("visibilitychange"));
}

beforeEach(() => {
    heard = [];
    tab = new BroadcastChannel(sessionChannel);
    tab.addEventListener("message", (event: MessageEvent<unknown>) => heard.push(event.data));
});

afterEach(() => {
    stop();
    tab.close();
    vi.useRealTimers();
});

describe("watchIdentity between the tabs", () => {
    it("tells the other tabs whose context was loaded and forgotten, and nothing but the identifier", async () => {
        const { queryClient, leave } = watch();
        mockApi("get", "/api/v1/auth/context", makeAuthContext(own));

        await reloadAuthContext(queryClient);
        forgetLocally(queryClient);

        await vi.waitFor(() => expect(heard).toEqual([{ userId: own.id }, { userId: null }]));
        expect(leave).not.toHaveBeenCalled();
    });

    it.each([
        ["somebody else", other.id, other],
        ["nobody", null, null],
    ])("forgets the person and leaves when the server confirms the sign-in of %s", async (_, userId, user) => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(user));
        const { queryClient, leave } = watch(own);

        tab.postMessage({ userId });

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(userId));
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
        // What the page forgets on its way out is no sign-out: the tab that signed in must not follow it.
        await settle();
        expect(heard).toEqual([]);
    });

    it("keeps the page and its data when the server still names its own person", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(own));
        const { queryClient, leave } = watch(own);

        tab.postMessage({ userId: null });
        await vi.waitFor(() => expect(calls).toHaveLength(1));
        await settle();

        expect(leave).not.toHaveBeenCalled();
        expect(queryClient.getQueryData(["chats", "list"])).toEqual([]);
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user?.id).toBe(own.id);
    });

    it("follows the server's answer, not the message", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const { leave } = watch(own);

        tab.postMessage({ userId: other.id });

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(null));
    });

    it("asks once for many messages, and once more after the pause for those that came later", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(own));
        const { leave } = watch(own);

        for (let i = 0; i < 30; i++) {
            tab.postMessage({ userId: other.id });
        }

        await vi.waitFor(() => expect(calls).toHaveLength(1));
        for (let i = 0; i < 30; i++) {
            tab.postMessage({ userId: null });
        }

        await settle();
        expect(calls).toHaveLength(1);

        await vi.waitFor(() => expect(calls).toHaveLength(2), { timeout: messageCheckInterval + 1000 });
        await settle();
        expect(calls).toHaveLength(2);
        expect(leave).not.toHaveBeenCalled();
    });

    it("asks for a message right after the page was shown, whose own question was answered already", async () => {
        let user: typeof own | null = own;
        const calls = mockApi("get", "/api/v1/auth/context", () => Response.json(makeAuthContext(user)));
        const { leave } = watch(own);
        show();
        await vi.waitFor(() => expect(calls).toHaveLength(1));
        await settle();

        user = null;
        tab.postMessage({ userId: null });

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(null));
    });

    it("asks again when a message comes while the server is answering", async () => {
        let answer: () => void = () => undefined;
        const held = new Promise<void>((resolve) => {
            answer = resolve;
        });
        let asked = 0;
        const calls = mockApi("get", "/api/v1/auth/context", async () => {
            if (asked++ > 0) {
                return Response.json(makeAuthContext(other));
            }

            await held;
            return Response.json(makeAuthContext(own));
        });
        const { leave } = watch(own);
        show();
        await vi.waitFor(() => expect(calls).toHaveLength(1));

        tab.postMessage({ userId: other.id });
        await settle();
        expect(calls).toHaveLength(1);
        answer();

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(other.id));
    });

    it("stays while the server does not answer a message", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", () => problem(503, "unavailable"));
        const { queryClient, leave } = watch(own);

        tab.postMessage({ userId: null });
        await vi.waitFor(() => expect(calls).toHaveLength(1));
        await settle();

        expect(calls).toHaveLength(1);
        expect(leave).not.toHaveBeenCalled();
        expect(queryClient.getQueryData(["chats", "list"])).toEqual([]);
    });

    it("repeats a question the server did not answer, after the longer pause and without another message (review R6-D05)", async () => {
        vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "Date"] });
        let up = false;
        const calls = mockApi("get", "/api/v1/auth/context", () =>
            up ? Response.json(makeAuthContext(null)) : problem(503, "unavailable"),
        );
        const { queryClient, leave } = watch(own);

        // The message comes, the question goes out and the refusal comes back: 200 ms of the faked time at most.
        tab.postMessage({ userId: null });
        await arrive();
        await pass(100);
        await arrive();
        await pass(100);
        await arrive();
        expect(calls).toHaveLength(1);
        expect(leave).not.toHaveBeenCalled();

        // The message still stands, though nobody repeats it and the page is not shown again: the server is asked once
        // more, no sooner than a page shown again would ask.
        up = true;
        await pass(identityCheckInterval - 1000);
        await arrive();
        expect(calls).toHaveLength(1);
        expect(leave).not.toHaveBeenCalled();

        await pass(2000);
        await arrive();
        await pass(200);

        expect(calls).toHaveLength(2);
        expect(leave).toHaveBeenCalledExactlyOnceWith(null);
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
    });

    it("stays for its own identity, for the end of the sign-in on the same channel and before its context loaded", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const signedIn = watch(own);
        tab.postMessage({ userId: own.id });
        tab.postMessage({ at: Date.now(), canExtend: true });
        tab.postMessage({ userId: 7 });
        await settle();
        expect(signedIn.leave).not.toHaveBeenCalled();
        stop();

        const loading = watch();
        tab.postMessage({ userId: other.id });
        await settle();
        expect(loading.leave).not.toHaveBeenCalled();
        expect(calls).toHaveLength(0);
    });

    it("keeps a page that would lose something for good", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(own));
        const { leave } = watch(null);
        const page = renderHook(() => usePageHold());
        tab.postMessage({ userId: own.id });
        await settle();
        expect(leave).not.toHaveBeenCalled();
        expect(calls).toHaveLength(0);

        page.unmount();
        tab.postMessage({ userId: own.id });
        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(own.id));
    });

    // Review R6-E01: a page that is let go shows data again, so it asks at once for what it missed.
    it("asks for the identity it missed as soon as nothing holds the page", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(other));
        const { queryClient, leave } = watch(own);
        const page = renderHook(({ holds }) => usePageHold(holds), { initialProps: { holds: true } });
        tab.postMessage({ userId: other.id });
        await settle();
        expect(leave).not.toHaveBeenCalled();

        page.rerender({ holds: false });

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(other.id));
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
    });

    it("asks nothing when a held page missed nothing", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(own));
        watch(own);

        renderHook(() => usePageHold()).unmount();
        await settle();

        expect(calls).toHaveLength(0);
    });

    it("leaves when its own context comes back with somebody else", async () => {
        const { queryClient, leave } = watch(own);
        mockApi("get", "/api/v1/auth/context", makeAuthContext(other));

        await reloadAuthContext(queryClient);

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(other.id));
    });
});

describe("watchIdentity without a message", () => {
    it("asks the server when the page is shown again, at most every few seconds", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(own));
        const { leave } = watch(own);

        show();
        await vi.waitFor(() => expect(calls).toHaveLength(1));
        await settle();
        show();
        await settle();

        expect(calls).toHaveLength(1);
        expect(leave).not.toHaveBeenCalled();
    });

    it("leaves when the server names somebody else", async () => {
        mockApi("get", "/api/v1/auth/context", makeAuthContext(other));
        const { queryClient, leave } = watch(own);

        show();

        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(other.id));
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.user).toBeNull();
    });

    it("stays when the server does not answer", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", () => problem(503, "unavailable"));
        const { leave } = watch(own);

        show();
        await vi.waitFor(() => expect(calls).toHaveLength(1));
        await settle();

        expect(leave).not.toHaveBeenCalled();
    });

    it("asks after a refused antiforgery token and after no other refusal", async () => {
        const calls = mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const { leave } = watch(own);

        mockApi("post", "/api/v1/auth/logout", () => problem(400, "validation"));
        await api.POST("/api/v1/auth/logout");
        await settle();
        expect(calls).toHaveLength(0);

        mockApi("post", "/api/v1/auth/logout", () => problem(400, "antiforgery"));
        await api.POST("/api/v1/auth/logout");
        await vi.waitFor(() => expect(leave).toHaveBeenCalledExactlyOnceWith(null));
    });
});
