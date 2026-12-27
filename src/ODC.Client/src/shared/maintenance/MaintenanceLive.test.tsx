import { act, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { emitLive, holdLive } from "@/shared/realtime/fakeLive";
import { makeMaintenance } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { MaintenanceLive } from "./MaintenanceLive";
import { maintenanceKeys } from "./status";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

beforeEach(() => {
    holdLive.mockClear();
});

describe("the live connection of a page during a maintenance", () => {
    it("waits for the first answer and starts at once in a cabinet that works", async () => {
        mockApi("get", "/api/v1/maintenance", makeMaintenance("None"));
        renderPage(<MaintenanceLive />);

        // Held before anything else that listens could knock, then let go without a pause.
        expect(holdLive.mock.calls[0]).toEqual([true]);
        await waitFor(() => expect(holdLive).toHaveBeenLastCalledWith(false, 0));
    });

    it("is held while the cabinet is closed and comes back after a pause of its own once it opens", async () => {
        vi.spyOn(Math, "random").mockReturnValue(0.5);
        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full"));
        const { queryClient } = renderPage(<MaintenanceLive />);
        await waitFor(() => expect(queryClient.getQueryData(maintenanceKeys.status)).toBeDefined());
        expect(holdLive.mock.calls.every(([hold]) => hold === true)).toBe(true);

        mockApi("get", "/api/v1/maintenance", makeMaintenance("None"));
        await act(() => queryClient.refetchQueries({ queryKey: maintenanceKeys.status }));
        await waitFor(() => expect(holdLive).toHaveBeenLastCalledWith(false, expect.any(Number)));
        const pause = holdLive.mock.lastCall?.[1] as number;
        expect(pause).toBeGreaterThan(0);
        expect(pause).toBeLessThanOrEqual(5000);
    });

    it("does not hold an administrator who works in spite of the maintenance", async () => {
        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full", {}, { canManage: true, bypass: true }));
        renderPage(<MaintenanceLive />);
        await waitFor(() => expect(holdLive).toHaveBeenLastCalledWith(false, 0));
    });

    it("holds nothing when the server does not say where the cabinet stands", async () => {
        mockApi("get", "/api/v1/maintenance", 500);
        renderPage(<MaintenanceLive />);
        await waitFor(() => expect(holdLive).toHaveBeenLastCalledWith(false, 0));
    });

    it("asks for the state when the server tells of a change and lets the connection go when the page leaves", async () => {
        const asked = mockApi("get", "/api/v1/maintenance", makeMaintenance("None"));
        const { unmount } = renderPage(<MaintenanceLive />);
        await waitFor(() => expect(asked).toHaveLength(1));

        vi.spyOn(Math, "random").mockReturnValue(0);
        emitLive("MaintenanceChanged");
        await waitFor(() => expect(asked.length).toBeGreaterThan(1));

        holdLive.mockClear();
        unmount();
        expect(holdLive).toHaveBeenLastCalledWith(false);
    });
});
