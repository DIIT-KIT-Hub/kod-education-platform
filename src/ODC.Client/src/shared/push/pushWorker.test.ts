import { readFileSync } from "node:fs";
import { join } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";

/**
 * What a listener of the worker gets.
 */
type Listener = (event: Record<string, unknown>) => void;

/** The listeners the worker registered. */
const listeners = new Map<string, Listener>();

/** Shows a notification. */
const showNotification = vi.fn(() => Promise.resolve());

/** Opens a tab. */
const openWindow = vi.fn(() => Promise.resolve(null));

/** The open tabs. */
const matchAll = vi.fn<() => Promise<{ url: string; focus: () => Promise<void> }[]>>();

beforeEach(() => {
    listeners.clear();
    showNotification.mockClear();
    openWindow.mockClear();
    matchAll.mockReset().mockResolvedValue([]);
    const scope = {
        location: { origin: "https://odc.example.com" },
        registration: { showNotification },
        clients: { matchAll, openWindow },
        skipWaiting: vi.fn(),
        addEventListener: (type: string, listener: Listener) => listeners.set(type, listener),
    };
    const run = new Function("self", readFileSync(join(process.cwd(), "public", "push-worker.js"), "utf8")) as (self: unknown) => void;
    run(scope);
});

/**
 * Raises an event of the worker and waits for its work.
 * @param type The event.
 * @param event What it carries.
 */
async function raise(type: string, event: Record<string, unknown>): Promise<void> {
    let work: unknown;
    listeners.get(type)?.({ ...event, waitUntil: (promise: unknown) => (work = promise) });
    await work;
}

/**
 * Clicks a notification.
 * @param address Where it leads.
 */
async function click(address: unknown): Promise<void> {
    await raise("notificationclick", { notification: { close: vi.fn(), data: { address } } });
}

describe("push-worker.js", () => {
    it("shows what the server sent, with an address of the cabinet only", async () => {
        const message = { title: "Документ очікує Вашого підпису", body: "Наказ № 5", url: "/o/ORG/documents/5", tag: "n1", lang: "uk" };
        await raise("push", { data: { json: () => message } });
        await raise("push", { data: { json: () => ({ ...message, url: "https://example.com/" }) } });

        expect(showNotification).toHaveBeenNthCalledWith(1, "Документ очікує Вашого підпису", {
            body: "Наказ № 5",
            icon: "/favicon.svg",
            lang: "uk",
            tag: "n1",
            data: { address: "https://odc.example.com/o/ORG/documents/5" },
        });
        expect(showNotification).toHaveBeenNthCalledWith(
            2,
            "Документ очікує Вашого підпису",
            expect.objectContaining({ data: { address: "https://odc.example.com/" } }),
        );
    });

    it("shows something even for a message it cannot read", async () => {
        await raise("push", { data: null });
        expect(showNotification).toHaveBeenCalledExactlyOnceWith("КОД", expect.objectContaining({ body: "" }));
    });

    it("shows the tab that is already there and leaves the others alone", async () => {
        const [there, other] = [vi.fn(() => Promise.resolve()), vi.fn(() => Promise.resolve())];
        matchAll.mockResolvedValue([
            { url: "https://odc.example.com/chats", focus: other },
            { url: "https://odc.example.com/documents/5", focus: there },
        ]);

        await click("https://odc.example.com/documents/5");
        expect(there).toHaveBeenCalledOnce();
        expect(openWindow).not.toHaveBeenCalled();

        await click("https://example.com/");
        expect(openWindow).toHaveBeenCalledExactlyOnceWith("https://odc.example.com/");
        expect(other).not.toHaveBeenCalled();
    });
});
