import { afterEach, describe, expect, it, vi } from "vitest";
import { mockApi, problem } from "@/test/server";
import { makeOrdered } from "@/test/jobs";
import { api } from "./client";
import { orders } from "./requestKey";
import { toFormData } from "./formData";

/** The header with the key. */
const header = "Idempotency-Key";

/**
 * Orders the archive of a case.
 * @param id The case.
 * @returns The answer.
 */
const order = (id: string) => api.POST("/api/v1/case-files/{id}/archive", { headers: orders, params: { path: { id } } });

/**
 * Gives a file of users to the cabinet.
 * @param text What is in it.
 * @returns The answer.
 */
const give = (text: string) =>
    api.POST("/api/v1/imports/{kind}", {
        headers: orders,
        params: { path: { kind: "people.users" } },
        body: { file: new File([text], "users.csv", { type: "text/csv" }) },
        bodySerializer: toFormData,
    });

afterEach(() => {
    vi.useRealTimers();
});

describe("requestKeys (R12-F08)", () => {
    it("gives every order a key of its own once the former one was answered", async () => {
        const calls = mockApi("post", "/api/v1/case-files/{id}/archive", makeOrdered);
        await order("a");
        await order("a");

        const [first, second] = calls.map((call) => call.headers.get(header));
        expect(first).toMatch(/^[\da-f-]{36}$/);
        expect(second).not.toBe(first);
    });

    it("sends the same order with the same key while nobody answered, and another one with another", async () => {
        const calls = mockApi("post", "/api/v1/case-files/{id}/archive", () => problem(504, "unavailable", "Немає відповіді."));
        await order("b");
        await order("b");
        await order("c");

        const [first, second, third] = calls.map((call) => call.headers.get(header));
        expect(second).toBe(first);
        expect(third).not.toBe(first);
    });

    it("forgets the key of an order nobody answered after ten minutes (R16-08)", async () => {
        vi.useFakeTimers({ toFake: ["Date"], now: new Date("2027-01-01T10:00:00Z") });
        const calls = mockApi("post", "/api/v1/case-files/{id}/archive", () => problem(504, "unavailable", "Немає відповіді."));
        await order("d");
        vi.setSystemTime(new Date("2027-01-01T10:09:00Z"));
        await order("d");
        vi.setSystemTime(new Date("2027-01-01T10:20:00Z"));
        await order("d");

        const [first, second, third] = calls.map((call) => call.headers.get(header));
        expect(second).toBe(first);
        expect(third).not.toBe(first);
    });

    it("knows a file by its content", async () => {
        const calls = mockApi("post", "/api/v1/imports/{kind}", () => problem(504, "unavailable", "Немає відповіді."));
        await give("один");
        await give("один");
        await give("інше");

        const [first, second, third] = calls.map((call) => call.headers.get(header));
        expect(second).toBe(first);
        expect(third).not.toBe(first);
    });

    it("leaves other requests without a key", async () => {
        const calls = mockApi("post", "/api/v1/case-files/{id}/closure");
        await api.POST("/api/v1/case-files/{id}/closure", { params: { path: { id: "a" } } });

        expect(calls[0]?.headers.has(header)).toBe(false);
    });
});
