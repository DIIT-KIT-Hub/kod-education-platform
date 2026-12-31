import { describe, expect, it } from "vitest";
import { PixelRoom } from "./pixelRoom";

/**
 * A piece of work that ends when it is told to.
 * @returns The work and its end.
 */
function makeWork() {
    let end = (): void => undefined;
    const done = new Promise<void>((resolve) => (end = resolve));
    const work = { isBegun: false, end: () => end(), run: () => ((work.isBegun = true), done) };
    return work;
}

/** Lets everything that waits for nothing go on. */
const settle = () => new Promise((resolve) => setTimeout(resolve));

describe("PixelRoom (R3-F01)", () => {
    it("lets pages in while there is room, the others in their order", async () => {
        const room = new PixelRoom(100);
        const [first, second, third] = [makeWork(), makeWork(), makeWork()];
        const { signal } = new AbortController();
        void room.run(60, signal, first.run);
        void room.run(60, signal, second.run);
        void room.run(10, signal, third.run);
        await settle();
        expect([first, second, third].map((work) => work.isBegun)).toEqual([true, false, false]);

        first.end();
        await settle();
        expect([second.isBegun, third.isBegun]).toEqual([true, true]);
    });

    it("gives back the place of a page that left or failed", async () => {
        const room = new PixelRoom(100);
        const holds = makeWork();
        void room.run(100, new AbortController().signal, holds.run);
        const leaving = new AbortController();
        const left = room.run(100, leaving.signal, () => Promise.resolve("left"));
        const next = room.run(100, new AbortController().signal, () => Promise.reject(new Error("broken")));
        leaving.abort();
        await expect(left).rejects.toThrow();
        holds.end();
        await expect(next).rejects.toThrow("broken");
        await expect(room.run(100, new AbortController().signal, () => Promise.resolve("in"))).resolves.toBe("in");
    });
});
