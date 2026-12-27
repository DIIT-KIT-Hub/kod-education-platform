import { describe, expect, it } from "vitest";
import { ApiError, retryAfterOf, unwrap } from "@/shared/api/problem";
import { retryLoad, retryPause } from "@/shared/api/retry";

/**
 * Builds a failure that names when to try again.
 * @param status The status.
 * @param retryAfter The time in milliseconds, when the server named one.
 * @returns The error.
 */
const failure = (status: number, retryAfter?: number) => new ApiError(status, "x", "", "", "", retryAfter);

describe("a failed load", () => {
    it("is not asked for again after a refusal", () => {
        expect(retryLoad(0, failure(404))).toBe(false);
        expect(retryLoad(0, failure(409, 1000))).toBe(false);
        expect(retryLoad(0, failure(429))).toBe(false);
    });

    it("is asked for again twice after a failure of the server or the network", () => {
        expect(retryLoad(0, failure(500))).toBe(true);
        expect(retryLoad(1, new TypeError("fetch"))).toBe(true);
        expect(retryLoad(2, failure(500))).toBe(false);
        expect(retryPause(1, failure(500))).toBe(2000);
    });

    it("is not asked for again during a maintenance", () => {
        expect(retryLoad(0, new ApiError(503, "maintenance", "", "", "", 1000))).toBe(false);
        expect(retryLoad(0, new ApiError(503, "maintenance_read_only", ""))).toBe(false);
    });

    it("waits as long as the server asks, unless that is too long for a page", () => {
        expect(retryLoad(0, failure(429, 5000))).toBe(true);
        expect(retryLoad(0, failure(503, 5000))).toBe(true);
        expect(retryLoad(0, failure(429, 60_000))).toBe(false);
        expect(retryLoad(0, failure(503, 30_000))).toBe(false);
        expect(retryPause(0, failure(429, 5000))).toBeGreaterThanOrEqual(5000);
        expect(retryPause(0, failure(429, 5000))).toBeLessThan(6001);
    });
});

describe("Retry-After", () => {
    it("is read in seconds and as a date", () => {
        expect(retryAfterOf("5")).toBe(5000);
        expect(retryAfterOf("Tue, 22 Dec 2026 10:00:10 GMT", Date.UTC(2026, 11, 22, 10, 0, 0))).toBe(10_000);
        expect(retryAfterOf("Tue, 22 Dec 2026 10:00:10 GMT", Date.UTC(2026, 11, 22, 11, 0, 0))).toBe(0);
    });

    it("is unknown when it is missing or unreadable", () => {
        expect(retryAfterOf(null)).toBeUndefined();
        expect(retryAfterOf("soon")).toBeUndefined();
    });

    it("reaches the error of a refused call", async () => {
        const response = new Response(null, { status: 429, headers: { "Retry-After": "7" } });
        await expect(
            unwrap(Promise.resolve({ error: { code: "too_many_requests", detail: "Забагато запитів." }, response })),
        ).rejects.toMatchObject({
            code: "too_many_requests",
            retryAfter: 7000,
        });
    });
});
