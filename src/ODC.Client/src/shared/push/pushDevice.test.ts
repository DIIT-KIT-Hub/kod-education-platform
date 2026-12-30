import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { mockApi } from "@/test/server";
import { findSubscription, fingerprintOf, pushSupport, subscribeBrowser } from "./browserPush";
import { forgetPush, renewPush, turnPushOff, turnPushOn } from "./pushDevice";

vi.mock("./browserPush", async (importOriginal) => ({
    ...(await importOriginal<typeof import("./browserPush")>()),
    pushSupport: vi.fn(),
    findSubscription: vi.fn(),
    subscribeBrowser: vi.fn(),
}));

/** The answer of the person to the question of the browser. */
const requestPermission = vi.fn<() => Promise<NotificationPermission>>();

/** Ends the subscription of the browser. */
const unsubscribe = vi.fn(() => Promise.resolve(true));

/**
 * A subscription of this browser.
 * @param endpoint Its address at the push service.
 * @returns The subscription.
 */
function makeSubscription(endpoint: string): PushSubscription {
    return { endpoint, unsubscribe, toJSON: () => ({ endpoint, keys: { p256dh: "key", auth: "secret" } }) } as unknown as PushSubscription;
}

/**
 * Mocks the person's browsers as the server lists them.
 * @param fingerprint The fingerprint of the only one.
 * @returns The recorded calls.
 */
function mockDevice(fingerprint: string) {
    return mockApi("get", "/api/v1/notifications/push", {
        publicKey: "public-key",
        devices: [{ id: "d-1", browser: "Chrome, Windows", createdAt: "2026-12-20T08:00:00Z", lastSuccessAt: null, fingerprint }],
    });
}

beforeEach(() => {
    unsubscribe.mockClear();
    requestPermission.mockReset().mockResolvedValue("granted");
    vi.stubGlobal("Notification", { permission: "granted", requestPermission });
    Object.defineProperty(navigator, "locks", {
        configurable: true,
        value: { request: (_name: string, work: () => Promise<void>) => work() },
    });
    vi.mocked(pushSupport).mockReset().mockReturnValue("supported");
    vi.mocked(findSubscription).mockReset().mockResolvedValue(null);
    vi.mocked(subscribeBrowser).mockReset().mockResolvedValue(makeSubscription("https://push.example.com/new"));
});

afterEach(async () => {
    vi.mocked(pushSupport).mockReturnValue("unsupported");
    // Removes the cookie of the test.
    await forgetPush();
    Reflect.deleteProperty(navigator, "locks");
    vi.unstubAllGlobals();
});

describe("turnPushOn", () => {
    it("asks the person first and tells the server only after a yes", async () => {
        const calls = mockApi("post", "/api/v1/notifications/push");
        requestPermission.mockResolvedValueOnce("denied");
        expect(await turnPushOn("public-key")).toBe("denied");
        expect(subscribeBrowser).not.toHaveBeenCalled();

        expect(await turnPushOn("public-key")).toBe("granted");
        expect(calls.map((call) => call.body)).toEqual([{ endpoint: "https://push.example.com/new", p256dh: "key", auth: "secret" }]);
    });

    it("leaves no subscription the server does not know of", async () => {
        mockApi("post", "/api/v1/notifications/push", 409);
        await expect(turnPushOn("public-key")).rejects.toThrow();
        expect(unsubscribe).toHaveBeenCalledOnce();
    });
});

describe("renewPush", () => {
    it("brings the notifications back after the storage was emptied, only to the person who had them here", async () => {
        const subscriptions = mockApi("post", "/api/v1/notifications/push");
        const removals = mockApi("delete", "/api/v1/notifications/push/{id}");
        await turnPushOn("public-key");
        const fingerprint = await fingerprintOf("https://push.example.com/new");

        // The subscription stands and is the person's: nothing changes.
        vi.mocked(findSubscription).mockResolvedValue(makeSubscription("https://push.example.com/new"));
        mockDevice(fingerprint);
        await renewPush();
        expect(subscriptions).toHaveLength(1);
        expect(unsubscribe).not.toHaveBeenCalled();

        // It is gone.
        vi.mocked(findSubscription).mockResolvedValue(null);
        await renewPush();
        expect(removals.map((call) => call.path)).toEqual(["/api/v1/notifications/push/d-1"]);
        expect(subscriptions).toHaveLength(2);

        // Somebody else is signed in: nothing is turned on, and this browser is forgotten.
        const others = mockDevice("another");
        await renewPush();
        await renewPush();
        expect(others).toHaveLength(1);
        expect(subscriptions).toHaveLength(2);
    });

    it("ends the notifications of whoever had them here before (review R6-E02)", async () => {
        const subscriptions = mockApi("post", "/api/v1/notifications/push");
        await turnPushOn("public-key");

        // They closed the browser without signing out, and somebody else signed in: the subscription still stands.
        vi.mocked(findSubscription).mockResolvedValue(makeSubscription("https://push.example.com/new"));
        const reads = mockDevice("another");
        await renewPush();
        expect(unsubscribe).toHaveBeenCalledOnce();
        expect(subscriptions).toHaveLength(1);

        // The cookie went with it: nothing is asked again.
        vi.mocked(findSubscription).mockResolvedValue(null);
        await renewPush();
        expect(reads).toHaveLength(1);
    });

    it("ends a stranger's subscription without a cookie too, and leaves everything as it is when the server is silent", async () => {
        vi.mocked(findSubscription).mockResolvedValue(makeSubscription("https://push.example.com/new"));
        mockApi("get", "/api/v1/notifications/push", 503);
        await renewPush();
        expect(unsubscribe).not.toHaveBeenCalled();

        mockDevice("another");
        await renewPush();
        expect(unsubscribe).toHaveBeenCalledOnce();
    });

    it("asks nothing in a browser that never had them", async () => {
        const reads = mockDevice("any");
        await renewPush();
        expect(reads).toHaveLength(0);
    });
});

describe("turning off", () => {
    it("removes the subscription at the server and in the browser", async () => {
        vi.mocked(findSubscription).mockResolvedValue(makeSubscription("https://push.example.com/new"));
        const removals = mockApi("delete", "/api/v1/notifications/push/{id}");
        await turnPushOff("d-1");
        expect(removals).toHaveLength(1);
        expect(unsubscribe).toHaveBeenCalledOnce();
    });

    it("never fails a sign-out", async () => {
        vi.mocked(findSubscription).mockResolvedValue(makeSubscription("https://push.example.com/new"));
        const removals = mockApi("post", "/api/v1/notifications/push/removals", 503);
        await forgetPush();
        expect(removals.map((call) => call.body)).toEqual([{ endpoint: "https://push.example.com/new" }]);
        expect(unsubscribe).toHaveBeenCalledOnce();

        vi.mocked(findSubscription).mockRejectedValue(new Error("No worker."));
        await expect(forgetPush()).resolves.toBeUndefined();
    });
});
