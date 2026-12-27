import { renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

/** The states of a hub connection the module reads. */
const State = { Disconnected: "Disconnected", Connecting: "Connecting", Connected: "Connected" } as const;

/**
 * A hub connection driven by the test: `start` waits until the test lets it finish, and the test plays the server's
 * reconnects and closes through the callbacks the module registered.
 */
class FakeHub {
    state: string = State.Disconnected;
    readonly handlers = new Map<string, Set<(...args: unknown[]) => void>>();
    readonly invoked: { method: string; args: unknown[] }[] = [];
    starts = 0;
    stops = 0;
    reconnecting: () => void = () => undefined;
    reconnected: () => void = () => undefined;
    closed: () => void = () => undefined;
    private release: (() => void) | null = null;
    private failNext = refuseFirstStart;

    /**
     * Starts the connection; resolves when the test calls `finishStart`.
     * @returns The start.
     */
    start(): Promise<void> {
        this.starts++;
        this.state = State.Connecting;
        if (this.failNext) {
            this.failNext = false;
            this.state = State.Disconnected;
            return Promise.reject(new Error("refused"));
        }

        return new Promise((resolve) => {
            this.release = () => {
                this.state = State.Connected;
                resolve();
            };
        });
    }

    /** Lets the pending start finish. */
    finishStart(): void {
        this.release?.();
        this.release = null;
    }

    /** Makes the next start fail. */
    refuseNextStart(): void {
        this.failNext = true;
    }

    /**
     * Stops the connection.
     * @returns The stop.
     */
    stop(): Promise<void> {
        this.stops++;
        this.state = State.Disconnected;
        return Promise.resolve();
    }

    /**
     * Listens to a message.
     * @param message The message.
     * @param handler The handler.
     */
    on(message: string, handler: (...args: unknown[]) => void): void {
        const set = this.handlers.get(message) ?? new Set();
        set.add(handler);
        this.handlers.set(message, set);
    }

    /**
     * Stops listening.
     * @param message The message.
     * @param handler The handler.
     */
    off(message: string, handler: (...args: unknown[]) => void): void {
        this.handlers.get(message)?.delete(handler);
    }

    /**
     * Calls a hub method.
     * @param method The method.
     * @param args The arguments.
     * @returns The answer.
     */
    invoke(method: string, ...args: unknown[]): Promise<boolean> {
        this.invoked.push({ method, args });
        return Promise.resolve(true);
    }

    /**
     * Sends a hub method without an answer.
     * @param method The method.
     * @param args The arguments.
     * @returns The send.
     */
    send(method: string, ...args: unknown[]): Promise<void> {
        this.invoked.push({ method, args });
        return Promise.resolve();
    }

    /**
     * Delivers a server message to the listeners.
     * @param message The message.
     * @param args Its arguments.
     */
    emit(message: string, ...args: unknown[]): void {
        this.handlers.get(message)?.forEach((handler) => handler(...args));
    }

    /** @param callback Called while reconnecting. */
    onreconnecting(callback: () => void): void {
        this.reconnecting = callback;
    }

    /** @param callback Called after an automatic reconnect. */
    onreconnected(callback: () => void): void {
        this.reconnected = callback;
    }

    /** @param callback Called when the connection closed. */
    onclose(callback: () => void): void {
        this.closed = callback;
    }
}

const hubs: FakeHub[] = [];

/** The reconnect policies the module gave to the builder. */
const policies: { nextRetryDelayInMilliseconds: (context: { previousRetryCount: number }) => number | null }[] = [];

/** Whether the next connection refuses its first start. */
let refuseFirstStart = false;

vi.mock("@microsoft/signalr", () => ({
    HubConnectionState: State,
    LogLevel: { Warning: 3, Error: 4 },
    HubConnectionBuilder: class {
        /** @returns The builder. */
        withUrl(): this {
            return this;
        }

        /**
         * @param policy The reconnect policy.
         * @returns The builder.
         */
        withAutomaticReconnect(policy: (typeof policies)[number]): this {
            policies.push(policy);
            return this;
        }

        /** @returns The builder. */
        configureLogging(): this {
            return this;
        }

        /** @returns A new fake connection. */
        build(): FakeHub {
            const hub = new FakeHub();
            hubs.push(hub);
            return hub;
        }
    },
}));

/** What the server answers about the sign-in; a rejection is a server that cannot be reached. */
const askSession = vi.fn(() => Promise.resolve({ response: new Response(null, { status: 200 }) }));

vi.mock("@/shared/api/client", () => ({ api: { GET: (...args: []) => askSession(...args) } }));

/**
 * The connection the module built.
 * @returns The connection.
 */
function firstHub(): FakeHub {
    const hub = hubs[0];
    if (!hub) {
        throw new Error("The module built no connection.");
    }

    return hub;
}

/**
 * The module afresh (its connection and groups are module state).
 * @returns The module.
 */
async function freshLive(): Promise<typeof import("./live")> {
    vi.resetModules();
    return import("./live");
}

/**
 * Lets pending promise callbacks run.
 * @returns A task.
 */
async function settle(): Promise<void> {
    for (let i = 0; i < 50; i++) {
        await Promise.resolve();
    }
}

beforeEach(() => {
    hubs.length = 0;
    policies.length = 0;
    refuseFirstStart = false;
    askSession.mockReset();
    askSession.mockImplementation(() => Promise.resolve({ response: new Response(null, { status: 200 }) }));
});

afterEach(() => {
    vi.useRealTimers();
});

describe("the live connection", () => {
    it("starts once for every listener, delivers messages and stops listening on unmount", async () => {
        const live = await freshLive();
        const first = vi.fn();
        const second = vi.fn();
        const one = renderHook(() => live.useLiveEvent("NotificationReceived", first));
        const two = renderHook(() => live.useLiveEvent("NotificationReceived", second));

        expect(hubs).toHaveLength(1);
        const hub = firstHub();
        hub.finishStart();
        await settle();
        expect(hub.starts).toBe(1);

        hub.emit("NotificationReceived", { id: 1 }, 3);
        expect(first).toHaveBeenCalledWith({ id: 1 }, 3);
        expect(second).toHaveBeenCalledWith({ id: 1 }, 3);

        one.unmount();
        hub.emit("NotificationReceived", { id: 2 }, 4);
        expect(first).toHaveBeenCalledTimes(1);
        expect(second).toHaveBeenCalledTimes(2);
        two.unmount();
    });

    it("tells the pages to catch up after a reconnect", async () => {
        const live = await freshLive();
        const caughtUp = vi.fn();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined, caughtUp));
        const hub = firstHub();
        hub.finishStart();
        await settle();
        expect(caughtUp).not.toHaveBeenCalled();

        hub.reconnected();
        await settle();
        expect(caughtUp).toHaveBeenCalledTimes(1);
    });

    it("starts again after the server closed the connection, also after a refused start, and catches up", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        const caughtUp = vi.fn();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined, caughtUp));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        // The access token expired: the server closes; the first restart is refused, the next one (after a growing
        // pause: the connection had just come up) is let through.
        hub.state = State.Disconnected;
        hub.refuseNextStart();
        hub.closed();
        await vi.advanceTimersByTimeAsync(30_000);
        expect(hub.starts).toBe(3);
        hub.finishStart();
        await settle();
        expect(caughtUp).toHaveBeenCalledTimes(1);
    });

    it("lets a page that starts listening during a restart wait for that start instead of starting another", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        hub.state = State.Disconnected;
        hub.closed();
        await vi.advanceTimersByTimeAsync(30_000);
        expect(hub.starts).toBe(2);

        // The restart is still connecting when another page begins to listen: it shares that start.
        const later = vi.fn();
        renderHook(() => live.useLiveEvent("NotificationReceived", later));
        await settle();
        hub.finishStart();
        await settle();
        expect(hub.starts).toBe(2);
        hub.emit("NotificationReceived", { id: 1 });
        expect(later).toHaveBeenCalledWith({ id: 1 });
    });

    it("sends lossy signals only while connected and stops on sign-out", async () => {
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatTyping", () => undefined));
        const hub = firstHub();
        live.sendLive("Typing", "c1");
        expect(hub.invoked).toEqual([]);

        hub.finishStart();
        await settle();
        live.sendLive("Typing", "c1");
        expect(hub.invoked).toEqual([{ method: "Typing", args: ["c1"] }]);

        await live.disconnectLive();
        expect(hub.stops).toBe(1);
        live.sendLive("Typing", "c1");
        expect(hub.invoked).toHaveLength(1);
    });
});

describe("the live connection of a sign-in that ended", () => {
    beforeEach(() => {
        askSession.mockImplementation(() => Promise.resolve({ response: new Response(null, { status: 401 }) }));
    });

    it("asks once after the server closed it and never starts again", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();
        expect(askSession).not.toHaveBeenCalled();

        hub.state = State.Disconnected;
        hub.closed();
        await vi.advanceTimersByTimeAsync(120_000);

        expect(askSession).toHaveBeenCalledOnce();
        expect(askSession).toHaveBeenCalledWith("/api/v1/auth/session", expect.anything());
        expect(hub.starts).toBe(1);
        expect(hub.stops).toBe(1);
    });

    it("shares one question between the pages whose first start failed", async () => {
        vi.useFakeTimers();
        refuseFirstStart = true;
        const live = await freshLive();
        renderHook(() => {
            live.useLiveEvent("ChatMessageAdded", () => undefined);
            live.useLiveEvent("NotificationReceived", () => undefined);
        });
        await vi.advanceTimersByTimeAsync(120_000);

        expect(askSession).toHaveBeenCalledOnce();
        expect(firstHub().starts).toBe(1);
    });

    it("stops the automatic reconnects after the first that failed", async () => {
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        policies[0]?.nextRetryDelayInMilliseconds({ previousRetryCount: 0 });
        await settle();
        expect(askSession).not.toHaveBeenCalled();

        policies[0]?.nextRetryDelayInMilliseconds({ previousRetryCount: 1 });
        await settle();
        expect(askSession).toHaveBeenCalledOnce();
        expect(hub.stops).toBe(1);
    });
});

describe("the live connection while the cabinet is closed", () => {
    it("does not knock while it is held and starts, without a catch-up, once it is let go", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        live.holdLive(true);
        const caughtUp = vi.fn();
        const heard = vi.fn();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", heard, caughtUp));
        await vi.advanceTimersByTimeAsync(120_000);
        const hub = firstHub();
        expect(hub.starts).toBe(0);
        expect(askSession).not.toHaveBeenCalled();

        live.holdLive(false, 2000);
        await vi.advanceTimersByTimeAsync(1999);
        expect(hub.starts).toBe(0);
        await vi.advanceTimersByTimeAsync(1);
        expect(hub.starts).toBe(1);
        hub.finishStart();
        await settle();

        // A first connection missed nothing, and the page hears what comes over it.
        expect(caughtUp).not.toHaveBeenCalled();
        hub.emit("ChatMessageAdded", "x");
        expect(heard).toHaveBeenCalledWith("x");
    });

    it("leaves a connection that is up alone, does not bring a dropped one back and catches up when it is let go", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        const caughtUp = vi.fn();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined, caughtUp));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        live.holdLive(true);
        expect(hub.stops).toBe(0);
        expect(policies[0]?.nextRetryDelayInMilliseconds({ previousRetryCount: 0 })).toBeNull();

        // The server closed it (a restart during the works): nothing is asked and nothing starts.
        hub.state = State.Disconnected;
        hub.closed();
        await vi.advanceTimersByTimeAsync(120_000);
        expect(hub.starts).toBe(1);
        expect(askSession).not.toHaveBeenCalled();

        live.holdLive(false);
        await vi.advanceTimersByTimeAsync(0);
        expect(hub.starts).toBe(2);
        hub.finishStart();
        await settle();
        expect(caughtUp).toHaveBeenCalledTimes(1);
    });

    it("starts nothing when it is let go while nobody listens, and holds twice as once", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        live.holdLive(true);
        live.holdLive(true);
        const { unmount } = renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        unmount();
        live.holdLive(false);
        await vi.advanceTimersByTimeAsync(60_000);
        expect(firstHub().starts).toBe(0);
    });
});

describe("the live connection under failure", () => {
    it("keeps trying while the server cannot say whether the sign-in stands", async () => {
        vi.useFakeTimers();
        askSession.mockImplementation(() => Promise.reject(new TypeError("Failed to fetch")));
        refuseFirstStart = true;
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        await vi.advanceTimersByTimeAsync(1000);

        expect(askSession).toHaveBeenCalledOnce();
        expect(firstHub().starts).toBe(2);
    });

    it("drops a handler of a page that left before the connection came up", async () => {
        const live = await freshLive();
        const handler = vi.fn();
        const page = renderHook(() => live.useLiveEvent("NotificationReceived", handler));
        const hub = firstHub();

        page.unmount();
        hub.finishStart();
        await settle();
        hub.emit("NotificationReceived", { id: 1 });

        expect(handler).not.toHaveBeenCalled();
    });

    it("keeps trying after the first start was refused and catches up when it works", async () => {
        vi.useFakeTimers();
        refuseFirstStart = true;
        const live = await freshLive();
        const caughtUp = vi.fn();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined, caughtUp));
        const hub = firstHub();
        await settle();
        expect(hub.starts).toBe(1);

        await vi.advanceTimersByTimeAsync(1000);
        expect(hub.starts).toBe(2);
        hub.finishStart();
        await settle();

        expect(caughtUp).toHaveBeenCalledTimes(1);
    });

    it("does not start again when nobody listens any more", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        const page = renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        hub.state = State.Disconnected;
        hub.closed();
        page.unmount();
        await vi.advanceTimersByTimeAsync(60_000);
        expect(hub.starts).toBe(1);

        // A close after the last page left schedules nothing at all.
        hub.closed();
        await vi.advanceTimersByTimeAsync(60_000);
        expect(hub.starts).toBe(1);
    });

    it("does not start a connection that is already up again", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        hub.closed();
        await vi.advanceTimersByTimeAsync(60_000);

        expect(hub.starts).toBe(1);
    });

    it("waits longer after connections that dropped soon after coming up", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        hub.reconnecting();
        hub.reconnected();
        hub.state = State.Disconnected;
        hub.closed();
        await vi.advanceTimersByTimeAsync(2999);
        expect(hub.starts).toBe(1);
        await vi.advanceTimersByTimeAsync(1);
        expect(hub.starts).toBe(2);
    });

    it("restarts at once after a connection that lived long", async () => {
        vi.useFakeTimers();
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();

        await vi.advanceTimersByTimeAsync(20_000);
        hub.state = State.Disconnected;
        hub.closed();
        await vi.advanceTimersByTimeAsync(1);

        expect(hub.starts).toBe(2);
    });

    it("reconnects forever with pauses that grow up to half a minute", async () => {
        const live = await freshLive();
        renderHook(() => live.useLiveEvent("ChatMessageAdded", () => undefined));
        const policy = policies[0];
        if (!policy) {
            throw new Error("The module gave no reconnect policy.");
        }

        const pauses = [0, 1, 2, 3, 4, 5, 6, 7, 50].map((previousRetryCount) =>
            policy.nextRetryDelayInMilliseconds({ previousRetryCount }),
        );

        expect(pauses).toEqual([0, 1000, 3000, 5000, 10_000, 20_000, 30_000, 30_000, 30_000]);
    });

    it("ignores a signal the hub could not send and a sign-out without a connection", async () => {
        const live = await freshLive();
        await expect(live.disconnectLive()).resolves.toBeUndefined();

        renderHook(() => live.useLiveEvent("ChatTyping", () => undefined));
        const hub = firstHub();
        hub.finishStart();
        await settle();
        hub.send = () => Promise.reject(new Error("closed"));
        live.sendLive("Typing", "c1");
        await settle();

        expect(hub.state).toBe(State.Connected);
    });
});
