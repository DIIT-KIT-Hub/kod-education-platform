import { describe, expect, it, vi } from "vitest";
import { finallyDo } from "./finallyDo";

describe("finallyDo", () => {
    it("returns what the work returned and tells of its end afterwards", async () => {
        const order: string[] = [];

        const answer = await finallyDo(
            async () => {
                await Promise.resolve();
                order.push("work");
                return 42;
            },
            () => order.push("end"),
        );

        expect(answer).toBe(42);
        expect(order).toEqual(["work", "end"]);
    });

    it("tells of the end of work that failed and passes the failure on", async () => {
        const onEnd = vi.fn();
        const failure = new Error("no connection");

        await expect(finallyDo(() => Promise.reject(failure), onEnd)).rejects.toBe(failure);
        expect(onEnd).toHaveBeenCalledTimes(1);
    });
});
