import { afterEach, describe, expect, it, vi } from "vitest";
import { makeMaintenance } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi } from "@/test/server";
import { maintenanceKeys, maintenanceStatusQuery, pollPeriod, takeRefusal, type MaintenanceState } from "./status";

/** The server's time of these tests. */
const now = "2026-12-27T20:00:00.000Z";

/**
 * A query cache that knows a state.
 * @param state The state.
 * @returns The cache.
 */
function knowing(state?: MaintenanceState) {
    const queryClient = createTestQueryClient();
    if (state) {
        queryClient.setQueryData(maintenanceKeys.status, state);
    }

    return queryClient;
}

afterEach(() => {
    vi.useRealTimers();
});

describe("the state of the maintenance", () => {
    it("is kept with how far the server's clock is ahead", async () => {
        vi.useFakeTimers({ toFake: ["Date"], now: new Date("2026-12-27T19:50:00.000Z") });
        mockApi("get", "/api/v1/maintenance", makeMaintenance("ReadOnly", {}, { now }));

        const state = await knowing().fetchQuery(maintenanceStatusQuery);

        expect(state.clockOffset).toBe(10 * 60_000);
    });
});

describe("a refusal", () => {
    const notice = makeMaintenance("Full", {}, { now });

    it("becomes the state, which keeps who manages the maintenance", () => {
        const queryClient = knowing(makeMaintenance("None", {}, { now: "2026-12-27T19:59:00.000Z", canManage: true }));

        takeRefusal(queryClient, { closed: true, notice, retryAfter: 45_000 });

        expect(queryClient.getQueryData(maintenanceKeys.status)).toMatchObject({
            phase: "Full",
            canManage: true,
            bypass: false,
            retryAfter: 45_000,
        });
    });

    it("changes nothing when more is known since", () => {
        const known = makeMaintenance("None", {}, { now: "2026-12-27T20:00:05.000Z" });
        const queryClient = knowing(known);

        takeRefusal(queryClient, { closed: true, notice, retryAfter: undefined });

        expect(queryClient.getQueryData(maintenanceKeys.status)).toEqual(known);
    });

    it("of the proxy says only that the cabinet is closed", () => {
        const queryClient = knowing(makeMaintenance("None"));

        takeRefusal(queryClient, { closed: true, notice: undefined, retryAfter: 120_000 });

        expect(queryClient.getQueryData(maintenanceKeys.status)).toMatchObject({ phase: "Full", window: null, retryAfter: 120_000 });
    });
});

describe("how often a page asks", () => {
    it("is about once a minute, each page a little otherwise", () => {
        expect(pollPeriod(undefined, 0)).toBe(50_000);
        expect(pollPeriod(makeMaintenance("ReadOnly"), 1)).toBe(70_000);
    });

    it("follows the server while the cabinet is closed, within bounds", () => {
        const closed = makeMaintenance("Full");

        expect(pollPeriod(closed, 0)).toBe(30_000);
        expect(pollPeriod({ ...closed, retryAfter: 1000 }, 0)).toBe(15_000);
        expect(pollPeriod({ ...closed, retryAfter: 60_000 }, 0)).toBe(60_000);
        expect(pollPeriod({ ...closed, retryAfter: 3_600_000 }, 0)).toBe(120_000);
        expect(pollPeriod({ ...closed, bypass: true }, 0.5)).toBe(60_000);
    });
});
