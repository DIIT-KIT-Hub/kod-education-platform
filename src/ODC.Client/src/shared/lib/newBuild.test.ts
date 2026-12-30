import { http, HttpResponse } from "msw";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { server } from "@/test/server";
import { watchNewBuild } from "./newBuild";

/** Loads the page anew: the tests only count it. */
const reload = vi.fn();

let stop: () => void;

/**
 * Reports a chunk that did not load, as Vite does.
 * @returns The event.
 */
function failToLoad(): Event {
    const event = new Event("vite:preloadError", { cancelable: true });
    window.dispatchEvent(event);
    return event;
}

beforeEach(() => {
    sessionStorage.clear();
    reload.mockReset();
    stop = watchNewBuild(reload);
});

afterEach(() => {
    stop();
    vi.useRealTimers();
});

describe("watchNewBuild (R11-E05)", () => {
    it("reloads once when the server gives the page, and not again within a minute", async () => {
        const asked = vi.fn();
        server.use(
            http.get("*/", () => {
                asked();
                return HttpResponse.html("<!doctype html>");
            }),
        );

        failToLoad();
        failToLoad();
        await vi.waitFor(() => expect(reload).toHaveBeenCalledTimes(1));
        expect(asked).toHaveBeenCalledTimes(1);

        failToLoad();
        expect(asked).toHaveBeenCalledTimes(1);

        vi.useFakeTimers({ now: Date.now() + 61_000, toFake: ["Date"] });
        failToLoad();
        await vi.waitFor(() => expect(reload).toHaveBeenCalledTimes(2));
    });

    it.each([
        ["there is no connection", () => HttpResponse.error()],
        ["only the proxy answers", () => new HttpResponse("Обслуговування", { status: 503 })],
    ])("leaves the page as it is while %s, and asks again at the next failure", async (_, answer) => {
        const asked = vi.fn();
        server.use(
            http.get("*/", () => {
                asked();
                return answer();
            }),
        );

        // The failure stays the route's: its error page is shown.
        expect(failToLoad().defaultPrevented).toBe(false);
        await vi.waitFor(() => expect(asked).toHaveBeenCalledTimes(1));
        await new Promise((resolve) => setTimeout(resolve, 20));
        expect(reload).not.toHaveBeenCalled();

        failToLoad();
        await vi.waitFor(() => expect(asked).toHaveBeenCalledTimes(2));
        expect(reload).not.toHaveBeenCalled();
    });
});
