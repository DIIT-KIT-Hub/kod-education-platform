import { CancelledError, QueryClient } from "@tanstack/react-query";
import { describe, expect, it, vi } from "vitest";
import * as toasts from "@/shared/ui/Toast";
import { createQueryCache, isNetworkFailure, isRefusal, loadErrorMessage, mayHaveBeenMade, reportLoadError } from "./loadErrors";
import { ApiError } from "./problem";

/**
 * Watches the toasts shown during a test.
 * @returns The spy on {@link toasts.toast}.
 */
function watchToasts() {
    return vi.spyOn(toasts, "toast");
}

describe("loadErrorMessage", () => {
    it("uses the server's own message", () => {
        expect(loadErrorMessage(new ApiError(500, "server_error", "Сервер перевантажено."))).toBe("Сервер перевантажено.");
    });

    it("falls back to a general message for an answer without a message", () => {
        expect(loadErrorMessage(new ApiError(502, "502", ""))).toBe("Не вдалося завантажити дані. Спробуйте ще раз.");
    });

    it("says the server cannot be reached for a network failure", () => {
        expect(loadErrorMessage(new TypeError("Failed to fetch"))).toBe(
            "Не вдалося зв'язатися з сервером. Перевірте з'єднання й спробуйте ще раз.",
        );
    });
});

describe("a failure that is not a network failure", () => {
    it.each([
        ["a mistake in the page", new TypeError("Cannot read properties of undefined (reading 'id')")],
        ["an answer that could not be read", new SyntaxError("Unexpected end of JSON input")],
        ["a plain error", new Error("boom")],
        ["something thrown that is no error", "boom"],
    ])("does not say the server cannot be reached for %s", (_, error) => {
        expect(isNetworkFailure(error)).toBe(false);
        expect(loadErrorMessage(error)).toBe("Не вдалося завантажити дані. Спробуйте ще раз.");
    });

    it("knows the NetworkError of an environment that has no TypeError for it (happy-dom)", () => {
        expect(isNetworkFailure(new DOMException("Network error", "NetworkError"))).toBe(true);
        expect(isNetworkFailure(new DOMException("Aborted", "AbortError"))).toBe(false);
    });

    it.each(["Failed to fetch", "NetworkError when attempting to fetch resource.", "Load failed", "fetch failed"])(
        "knows the rejection of fetch: %s",
        (message) => {
            expect(isNetworkFailure(new TypeError(message))).toBe(true);
        },
    );
});

describe("isRefusal", () => {
    it.each([400, 403, 404, 409, 422])("treats %i as a refusal", (status) => {
        expect(isRefusal(new ApiError(status, "x", ""))).toBe(true);
    });

    // A limit of requests and a request that took too long say nothing of the item (R11-E03).
    it.each([401, 408, 429, 500, 503])("does not treat %i as a refusal", (status) => {
        expect(isRefusal(new ApiError(status, "x", ""))).toBe(false);
    });

    it("does not treat a network failure as a refusal", () => {
        expect(isRefusal(new TypeError("Failed to fetch"))).toBe(false);
    });
});

describe("mayHaveBeenMade (R11-E07)", () => {
    it.each<[string, unknown, boolean]>([
        ["a connection that broke", new TypeError("Failed to fetch"), true],
        ["a proxy without an answer", new ApiError(502, "502", ""), true],
        ["a proxy that waited too long", new ApiError(504, "504", ""), true],
        ["the proxy's own refusal", new ApiError(503, "unavailable", "Кабінет не відповідає."), true],
        ["a refusal of the application", new ApiError(400, "validation", "Перевірте дані."), false],
        ["a busy server", new ApiError(503, "database_busy", "Спробуйте ще раз."), false],
        ["a mistake in the page", new TypeError("x is undefined"), false],
    ])("judges %s", (_, error, expected) => {
        expect(mayHaveBeenMade(error)).toBe(expected);
    });
});

describe("reportLoadError", () => {
    it("shows the reason as an error toast by default", () => {
        const toast = watchToasts();

        reportLoadError(new ApiError(500, "server_error", "Сервер перевантажено."), undefined);

        expect(toast).toHaveBeenCalledWith("Сервер перевантажено.", { tone: "error" });
        toast.mockRestore();
    });

    it("stays quiet when the page reports the failure itself", () => {
        const toast = watchToasts();

        reportLoadError(new TypeError("Failed to fetch"), { loadErrors: "quiet" });

        expect(toast).not.toHaveBeenCalled();
        toast.mockRestore();
    });

    it("leaves a refusal to a page that shows it as content but still reports failures", () => {
        const toast = watchToasts();

        reportLoadError(new ApiError(404, "not_found", "Не знайдено."), { loadErrors: "refusal-is-content" });
        expect(toast).not.toHaveBeenCalled();

        reportLoadError(new ApiError(500, "server_error", "Збій."), { loadErrors: "refusal-is-content" });
        expect(toast).toHaveBeenCalledWith("Збій.", { tone: "error" });

        reportLoadError(new ApiError(429, "too_many_requests", "Забагато запитів."), { loadErrors: "refusal-is-content" });
        expect(toast).toHaveBeenCalledWith("Забагато запитів.", { tone: "error" });
        toast.mockRestore();
    });

    it("skips a 401 that ended the sign-in (the client leads to the sign-in page)", () => {
        const toast = watchToasts();

        reportLoadError(new ApiError(401, "401", "", "/api/v1/documents"), undefined);
        reportLoadError(new ApiError(401, "401", ""), undefined);

        expect(toast).not.toHaveBeenCalled();
        toast.mockRestore();
    });

    it("shows a 401 of a sign-in step, which carries its own message", () => {
        const toast = watchToasts();

        reportLoadError(new ApiError(401, "no_pending_sign_in", "Почніть вхід спочатку.", "/api/v1/auth/login/pending"), undefined);

        expect(toast).toHaveBeenCalledWith("Почніть вхід спочатку.", { tone: "error" });
        toast.mockRestore();
    });

    it("is quiet about a load refused while the cabinet is closed: the page of the maintenance says it", () => {
        const toast = watchToasts();

        reportLoadError(new ApiError(503, "maintenance", "Кабінет на обслуговуванні."), undefined);

        expect(toast).not.toHaveBeenCalled();
        toast.mockRestore();
    });

    it("ignores a cancelled load", () => {
        const toast = watchToasts();

        reportLoadError(new CancelledError(), undefined);

        expect(toast).not.toHaveBeenCalled();
        toast.mockRestore();
    });
});

describe("createQueryCache", () => {
    it("reports a failed query once, after its retries, with the query's meta", async () => {
        const toast = watchToasts();
        const client = new QueryClient({ queryCache: createQueryCache(), defaultOptions: { queries: { retry: 1, retryDelay: 0 } } });
        const load = vi.fn(() => Promise.reject(new ApiError(503, "unavailable", "Сервіс недоступний.")));

        await expect(client.fetchQuery({ queryKey: ["failing"], queryFn: load })).rejects.toBeInstanceOf(ApiError);

        expect(load).toHaveBeenCalledTimes(2);
        expect(toast).toHaveBeenCalledTimes(1);
        expect(toast).toHaveBeenCalledWith("Сервіс недоступний.", { tone: "error" });

        await expect(
            client.fetchQuery({
                queryKey: ["missing"],
                queryFn: () => Promise.reject(new ApiError(404, "x", "")),
                meta: { loadErrors: "refusal-is-content" },
                retry: false,
            }),
        ).rejects.toBeInstanceOf(ApiError);
        expect(toast).toHaveBeenCalledTimes(1);
        toast.mockRestore();
        client.clear();
    });
});
