import { afterEach, describe, expect, it, vi } from "vitest";
import { fingerprintOf, pushSupport, readBrowserPush, subscribeBrowser } from "./browserPush";

/**
 * Gives the browser what notifications need.
 * @param subscription The subscription it holds already.
 * @returns What the browser was asked to do.
 */
function makeBrowser(subscription: { readonly endpoint: string; readonly unsubscribe: () => Promise<boolean> } | null) {
    const pushManager = {
        getSubscription: vi.fn(() => Promise.resolve(subscription)),
        subscribe: vi.fn((options: PushSubscriptionOptionsInit) => Promise.resolve({ endpoint: "https://push.example.com/new", options })),
    };
    const register = vi.fn((address: string, options: RegistrationOptions) => Promise.resolve({ address, options }));
    const worker = { register, ready: Promise.resolve({ pushManager }), getRegistration: vi.fn(() => Promise.resolve({ pushManager })) };
    Object.defineProperty(navigator, "serviceWorker", { configurable: true, value: worker });
    vi.stubGlobal("PushManager", vi.fn());
    vi.stubGlobal("Notification", { permission: "granted" });
    return { pushManager, register, worker };
}

/**
 * Makes the browser call itself another one.
 * @param userAgent What it says.
 * @param touchPoints How many fingers its screen feels.
 */
function pretend(userAgent: string, touchPoints = 0): void {
    vi.spyOn(navigator, "userAgent", "get").mockReturnValue(userAgent);
    Object.defineProperty(navigator, "maxTouchPoints", { configurable: true, value: touchPoints });
}

afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, "serviceWorker");
    Reflect.deleteProperty(navigator, "maxTouchPoints");
});

describe("what a browser can do with notifications", () => {
    it("shows them where a worker, a push service and notifications are", () => {
        makeBrowser(null);

        expect(pushSupport()).toBe("supported");
    });

    it.each([
        ["an iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X)", 5, "needs-install"],
        ["an iPad that calls itself a Mac", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", 5, "needs-install"],
        ["a Mac", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", 0, "unsupported"],
        ["another old browser", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)", 10, "unsupported"],
    ] as const)("tells %s apart", (_name, userAgent, touchPoints, support) => {
        pretend(userAgent, touchPoints);

        expect(pushSupport()).toBe(support);
    });

    it("asks nothing of a browser that cannot", async () => {
        pretend("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

        expect(await readBrowserPush()).toEqual({ support: "unsupported", permission: "default", fingerprint: null });
    });
});

describe("the subscription of a browser", () => {
    it("is told by the fingerprint of its address, never by the address", async () => {
        const endpoint = "https://push.example.com/abc";
        makeBrowser({ endpoint, unsubscribe: () => Promise.resolve(true) });

        const state = await readBrowserPush();

        expect(state).toEqual({ support: "supported", permission: "granted", fingerprint: await fingerprintOf(endpoint) });
        expect(state.fingerprint).toMatch(/^[\w-]{43}$/);
    });

    it("is absent in a browser without the cabinet's worker", async () => {
        const { worker } = makeBrowser(null);
        worker.getRegistration.mockResolvedValue(undefined as never);

        expect((await readBrowserPush()).fingerprint).toBeNull();
    });

    it("is made anew, since the former one may be of another account", async () => {
        const unsubscribe = vi.fn(() => Promise.resolve(true));
        const { pushManager, register } = makeBrowser({ endpoint: "https://push.example.com/old", unsubscribe });

        const made = await subscribeBrowser("public-key");

        expect(register).toHaveBeenCalledWith("/push-worker.js", { scope: "/" });
        expect(unsubscribe).toHaveBeenCalledOnce();
        expect(pushManager.subscribe).toHaveBeenCalledWith({ userVisibleOnly: true, applicationServerKey: "public-key" });
        expect(made.endpoint).toBe("https://push.example.com/new");
    });
});
