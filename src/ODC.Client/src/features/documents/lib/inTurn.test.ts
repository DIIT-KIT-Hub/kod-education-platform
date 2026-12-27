import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/shared/api/problem";
import { inTurn, isRefusalOfOne, type InTurnOptions } from "./inTurn";

/**
 * Options that work, with changes.
 * @param changes What differs.
 * @returns The options.
 */
function options(changes: Partial<InTurnOptions>): InTurnOptions {
    return {
        work: () => Promise.resolve(),
        onProgress: () => undefined,
        describe: String,
        endsAll: (failure) => !isRefusalOfOne(failure),
        stopped: () => false,
        ...changes,
    };
}

describe("inTurn", () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    it("never has two documents under way", async () => {
        let atOnce = 0;
        let most = 0;
        const work = async () => {
            most = Math.max(most, ++atOnce);
            await Promise.resolve();
            atOnce--;
        };

        const { done } = await inTurn(["a", "b", "c"], options({ work }));

        expect(done).toEqual(["a", "b", "c"]);
        expect(most).toBe(1);
    });

    it("waits as long as a busy server asked before the next document, ten seconds at most", async () => {
        const worked: string[] = [];
        const work = (id: string) => {
            worked.push(id);
            return id === "a" ? Promise.reject(new ApiError(429, "too_many_requests", "Зачекайте.", "", "", 60_000)) : Promise.resolve();
        };

        const running = inTurn(["a", "b"], options({ work }));
        await vi.advanceTimersByTimeAsync(9_000);
        expect(worked).toEqual(["a"]);
        await vi.advanceTimersByTimeAsync(2_000);

        expect((await running).done).toEqual(["b"]);
        // Nothing is tried again by itself.
        expect(worked).toEqual(["a", "b"]);
    });

    it("stops at a failure that is not one document's, and when it is asked to", async () => {
        const lost = new TypeError("Failed to fetch");
        const worked: string[] = [];
        const work = (id: string) => {
            worked.push(id);
            return Promise.reject(lost);
        };

        expect(await inTurn(["a", "b"], options({ work }))).toEqual({ ended: lost, done: [] });
        expect(worked).toEqual(["a"]);
        expect(await inTurn(["a"], options({ stopped: () => true }))).toEqual({ ended: null, done: [] });
        expect(isRefusalOfOne(new ApiError(401, "unauthenticated", ""))).toBe(false);
        expect(isRefusalOfOne(new ApiError(503, "maintenance_read_only", ""))).toBe(false);
    });
});
