import { fireEvent } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, mockApi, problem } from "@/test/server";
import { endsSignIn } from "@/shared/api/problem";
import {
    idleWarning,
    lastWarning,
    reportInterval,
    sessionChannel,
    watchSession,
    type SessionEnd,
    type SessionWatchHandle,
} from "./sessionWatch";

const minute = 60_000;

/**
 * The server's side: when the person was last active and when the sign-in ends whatever they do.
 */
let activeAt = 0;
let absoluteAt = 0;
let watches: SessionWatchHandle[] = [];
let shown: (SessionEnd | null)[] = [];

/** Another tab of the browser. */
let tab: BroadcastChannel;

/**
 * What the server answers about the sign-in: an hour after the last activity, never past the longest time.
 * @returns The answer.
 */
function answer(): Response {
    const idleAt = activeAt + 60 * minute;
    const end = Math.min(idleAt, absoluteAt);
    return end <= Date.now()
        ? problem(401, "unauthenticated")
        : json({ secondsLeft: Math.floor((end - Date.now()) / 1000), canExtend: idleAt < absoluteAt });
}

/**
 * Answers both addresses like the server.
 * @returns The recorded questions and reports.
 */
function mockServer() {
    const asked = mockApi("get", "/api/v1/auth/session", answer);
    const reports = mockApi("put", "/api/v1/auth/session/activity", (request) => {
        activeAt = Math.max(activeAt, Date.now() - (request.body as { secondsAgo: number }).secondsAgo * 1000);
        return answer();
    });
    return { asked, reports };
}

/**
 * Starts a watch as a tab does.
 * @param show What to call instead of recording.
 * @returns The watch.
 */
async function open(show: (end: SessionEnd | null) => void = (end) => shown.push(end)): Promise<SessionWatchHandle> {
    const watch = watchSession(show);
    watches.push(watch);
    await pass(100);
    return watch;
}

/**
 * Lets time pass, in steps, so the answers arrive in between.
 * @param milliseconds How long.
 */
async function pass(milliseconds: number): Promise<void> {
    const step = Math.max(50, Math.min(milliseconds, minute / 2));
    for (let left = milliseconds; left > 0; left -= step) {
        await vi.advanceTimersByTimeAsync(Math.min(step, left));
        await vi.advanceTimersByTimeAsync(0);
        await new Promise<void>((resolve) => setImmediate(resolve));
        await new Promise<void>((resolve) => setImmediate(resolve));
    }
}

beforeEach(() => {
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout", "Date"] });
    activeAt = Date.now();
    absoluteAt = Date.now() + 12 * 60 * minute;
    shown = [];
    tab = new BroadcastChannel(sessionChannel);
});

afterEach(() => {
    tab.close();
    watches.forEach((watch) => watch.stop());
    watches = [];
    vi.useRealTimers();
});

describe("watchSession", () => {
    it("reports a person who types at most every two minutes and never warns them", async () => {
        const { reports } = mockServer();
        await open();

        for (let i = 0; i < 180; i++) {
            fireEvent.keyDown(document.body, { key: "a" });
            await pass(minute / 2);
        }

        expect(shown).toEqual([]);
        expect(reports.length).toBeGreaterThan(30);
        expect(reports.length).toBeLessThanOrEqual((90 * minute) / reportInterval + 1);
    });

    it("reports the last use of the page too, with the moment it was", async () => {
        const { reports } = mockServer();
        await open();
        fireEvent.pointerDown(document.body);
        await pass(minute);
        fireEvent.keyDown(document.body, { key: "a" });
        await pass(3 * minute);

        expect(reports.map((report) => report.body)).toEqual([{ secondsAgo: 0 }, { secondsAgo: 60 }]);
    });

    it("counts neither a page that moves by itself nor its own questions as activity", async () => {
        const { asked, reports } = mockServer();
        await open();
        fireEvent.pointerMove(document.body, { screenX: 5, screenY: 5 });
        fireEvent.pointerMove(document.body, { screenX: 5, screenY: 5 });
        fireEvent.scroll(document.body);
        await pass(59 * minute);

        expect(reports).toEqual([]);
        expect(asked).toHaveLength(2);
        expect(shown).toHaveLength(1);
    });

    it("warns two minutes before an idle sign-in ends and lets a movement prolong it", async () => {
        const { reports } = mockServer();
        await open();
        fireEvent.pointerMove(document.body, { screenX: 5, screenY: 5 });
        await pass(60 * minute - idleWarning - 5000);
        expect(shown).toEqual([]);
        await pass(6000);
        expect(shown).toEqual([{ at: expect.any(Number) as number, canExtend: true }]);

        fireEvent.pointerMove(document.body, { screenX: 9, screenY: 5 });
        await pass(1000);

        expect(reports).toHaveLength(1);
        expect(shown.at(-1)).toBeNull();
    });

    it("prolongs the sign-in when the person says they are here", async () => {
        const { reports } = mockServer();
        const watch = await open();
        await pass(59 * minute);
        watch.stay();
        await pass(1000);

        expect(reports).toHaveLength(1);
        expect(shown.at(-1)).toBeNull();
    });

    it("tells of the end nothing moves five minutes before it, and reports nothing then", async () => {
        absoluteAt = Date.now() + 30 * minute;
        const { reports } = mockServer();
        await open();
        fireEvent.keyDown(document.body, { key: "a" });
        await pass(30 * minute - lastWarning + 1000);

        expect(reports).toEqual([]);
        expect(shown).toEqual([{ at: expect.any(Number) as number, canExtend: false }]);
    });

    it("asks the server right after the end, whose 401 ends the sign-in on the page", async () => {
        const { asked } = mockServer();
        await open();
        await pass(60 * minute + 2000);

        expect(asked.length).toBeGreaterThanOrEqual(3);
        expect(endsSignIn(401, asked[0]?.path ?? "")).toBe(true);
        expect(endsSignIn(401, "/o/ORG/api/v1/auth/session/activity")).toBe(true);
        expect(endsSignIn(401, "/o/ORG/api/v1/auth/step-up/passkey")).toBe(true);
        expect(endsSignIn(401, "/api/v1/auth/login")).toBe(false);
    });

    it("makes a report that failed again after a pause, not at once", async () => {
        let down = true;
        mockApi("get", "/api/v1/auth/session", answer);
        const reports = mockApi("put", "/api/v1/auth/session/activity", () => (down ? problem(503, "unavailable") : answer()));
        await open();
        fireEvent.keyDown(document.body, { key: "a" });
        await pass(20_000);
        expect(reports).toHaveLength(1);

        down = false;
        await pass(20_000);
        expect(reports).toHaveLength(2);
        await pass(5 * minute);
        expect(reports).toHaveLength(2);
    });

    it("withdraws its warning when another tab learned of a later end, and heeds no other message", async () => {
        mockServer();
        await open();
        await pass(59 * minute);
        expect(shown).toHaveLength(1);

        tab.postMessage({ userId: null });
        tab.postMessage({ at: "later", canExtend: true });
        tab.postMessage(null);
        await pass(100);
        expect(shown).toHaveLength(1);

        activeAt = Date.now();
        tab.postMessage({ at: Date.now() + 60 * minute, canExtend: true });
        await pass(100);
        expect(shown).toHaveLength(2);
        expect(shown.at(-1)).toBeNull();
    });

    it("tells the other tabs the end it learned", async () => {
        mockServer();
        const heard: unknown[] = [];
        tab.addEventListener("message", (event: MessageEvent<unknown>) => heard.push(event.data));

        await open();

        expect(heard).toEqual([{ at: expect.any(Number) as number, canExtend: true }]);
    });

    it("drops an answer that a newer one from another tab overtook", async () => {
        let answered: () => void = () => undefined;
        const held = new Promise<void>((resolve) => {
            answered = resolve;
        });
        mockApi("get", "/api/v1/auth/session", async () => {
            await held;
            return json({ secondsLeft: 30, canExtend: true });
        });
        await open();

        tab.postMessage({ at: Date.now() + 60 * minute, canExtend: true });
        await pass(100);
        answered();
        await pass(100);

        expect(shown).toEqual([]);
    });

    it("asks at once when the page is shown after the planned moment, and not before it", async () => {
        const { asked } = mockServer();
        await open();
        expect(asked).toHaveLength(1);
        document.dispatchEvent(new Event("visibilitychange"));
        await pass(100);
        expect(asked).toHaveLength(1);

        // The computer slept: the clock went on, the timers did not.
        vi.setSystemTime(Date.now() + 59 * minute);
        document.dispatchEvent(new Event("visibilitychange"));
        await pass(100);

        expect(asked).toHaveLength(2);
        expect(shown).toEqual([{ at: expect.any(Number) as number, canExtend: true }]);
    });

    it("does nothing more once it is stopped", async () => {
        const { asked, reports } = mockServer();
        const watch = await open();
        watch.stop();

        fireEvent.keyDown(document.body, { key: "a" });
        await pass(61 * minute);

        expect(asked).toHaveLength(1);
        expect(reports).toEqual([]);
        expect(shown).toEqual([]);
    });

    it("does not warn in a tab nobody uses while the person works in another", async () => {
        mockServer();
        const idle: (SessionEnd | null)[] = [];
        await open((end) => idle.push(end));
        const working = await open();

        for (let i = 0; i < 80; i++) {
            // Both tabs share this window: what is typed reaches the server through the working one's own report.
            working.stay();
            await pass(minute);
        }

        expect(idle).toEqual([]);
    });
});
