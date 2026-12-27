import { describe, expect, it, vi } from "vitest";
import { onMaintenanceRefusal } from "@/shared/api/maintenance";
import {
    ApiError,
    describeError,
    endsSignIn,
    isMaintenanceRefusal,
    retryAfterOf,
    traceIdOf,
    unwrap,
    withSupportCode,
} from "@/shared/api/problem";

/** A trace identifier as the server sends it. */
const trace = "0af7651916cd43dd8448eb211c80319c";

/**
 * Stands in for the answer of a call.
 * @param status The HTTP status.
 * @param url The address that answered (empty: unknown).
 * @param headers The headers of the answer.
 * @returns The answer.
 */
function answer(status: number, url = "", headers: Record<string, string> = {}): Response {
    return { ok: status < 400, status, url, headers: new Headers(headers) } as Response;
}

/**
 * Reads the error a failed call throws.
 * @param error The body of the answer as openapi-fetch parsed it.
 * @param response The answer.
 * @returns The error.
 */
async function failureOf(error: unknown, response: Response): Promise<ApiError> {
    try {
        await unwrap(Promise.resolve({ error, response }));
    } catch (caught) {
        return caught as ApiError;
    }

    throw new Error("The call did not fail.");
}

describe("the trace identifier of a problem", () => {
    it("is read alone and from a traceparent, in lower case", () => {
        expect(traceIdOf(trace)).toBe(trace);
        expect(traceIdOf(` ${trace.toUpperCase()} `)).toBe(trace);
        expect(traceIdOf(`00-${trace}-b7ad6b7169203331-01`)).toBe(trace);
    });

    it("is empty for anything else", () => {
        expect(traceIdOf(undefined)).toBe("");
        expect(traceIdOf(42)).toBe("");
        expect(traceIdOf("not a trace")).toBe("");
        expect(traceIdOf(trace.slice(1))).toBe("");
    });
});

describe("Retry-After of an answer", () => {
    it("is nothing when the server named none or wrote something else", () => {
        expect(retryAfterOf(null)).toBeUndefined();
        expect(retryAfterOf("soon")).toBeUndefined();
    });

    it("is never negative for a date that passed", () => {
        expect(retryAfterOf("Tue, 22 Dec 2026 10:00:00 GMT", Date.UTC(2026, 11, 22, 10, 0, 30))).toBe(0);
        expect(retryAfterOf(" 7 ")).toBe(7000);
    });
});

describe("the result of a call", () => {
    it("is its data when the server answered well", async () => {
        await expect(unwrap(Promise.resolve({ data: { id: 1 }, response: answer(200) }))).resolves.toEqual({ id: 1 });
    });

    it("is an error with everything the problem tells", async () => {
        const error = await failureOf(
            { status: 503, title: "Service Unavailable", detail: "База даних зайнята.", code: "database_busy", traceId: trace },
            answer(503, "https://localhost/o/ORG/api/v1/documents?page=2", { "Retry-After": "3" }),
        );

        expect(error).toBeInstanceOf(ApiError);
        expect(error.name).toBe("ApiError");
        expect(error.message).toBe("База даних зайнята.");
        expect([error.status, error.code, error.detail]).toEqual([503, "database_busy", "База даних зайнята."]);
        expect([error.path, error.traceId, error.retryAfter]).toEqual(["/o/ORG/api/v1/documents", trace, 3000]);
    });

    it("takes the title of a problem that has neither a code nor a detail", async () => {
        const error = await failureOf({ title: "Bad Request" }, answer(400));

        expect([error.code, error.detail, error.path, error.traceId, error.retryAfter]).toEqual([
            "Bad Request",
            "Bad Request",
            "",
            "",
            undefined,
        ]);
    });

    it("has only the status when the answer is no problem", async () => {
        for (const body of [undefined, null, "<html>", { message: "no" }]) {
            const error = await failureOf(body, answer(502));

            expect([error.status, error.code, error.detail]).toEqual([502, "502", ""]);
        }
    });
});

describe("a refusal of the maintenance", () => {
    const notice = { now: "2026-12-27T20:00:00Z", phase: "ReadOnly", window: null };

    it("tells whoever listens, and carries the state with the server's own message", async () => {
        const heard = vi.fn();
        const stop = onMaintenanceRefusal(heard);
        const body = { code: "maintenance_read_only", detail: "Не збережено.", traceId: trace, maintenance: notice };
        const error = await failureOf(body, answer(503, "", { "Retry-After": "30" }));
        stop();

        expect(heard).toHaveBeenCalledExactlyOnceWith({ closed: false, notice, retryAfter: 30_000 });
        expect(error.maintenance).toEqual(notice);
        expect(isMaintenanceRefusal(error)).toBe(true);
        // Nothing is broken: there is no code to quote to the support.
        expect(describeError(error, "x")).toBe("Не збережено.");
    });

    it("has a message of the page's language when the proxy answered for a stopped server", async () => {
        const error = await failureOf({ code: "maintenance", detail: "Static." }, answer(503));

        expect(error.maintenance).toBeUndefined();
        expect(error.detail).toMatch(/^Кабінет на обслуговуванні/);
    });

    it("is nothing else that is unavailable", async () => {
        const heard = vi.fn();
        const stop = onMaintenanceRefusal(heard);
        const error = await failureOf({ code: "database_busy", detail: "Зайнято." }, answer(503));
        stop();

        expect(heard).not.toHaveBeenCalled();
        expect(isMaintenanceRefusal(error)).toBe(false);
    });
});

describe("the message of a failure", () => {
    it("is the server's own when it sent one, else the page's", () => {
        expect(describeError(new ApiError(409, "duplicate", "Така назва вже є."), "Не вдалося зберегти.")).toBe("Така назва вже є.");
        expect(describeError(new ApiError(502, "502", ""), "Не вдалося зберегти.")).toBe("Не вдалося зберегти.");
        expect(describeError(new TypeError("fetch"), "Не вдалося зберегти.")).toBe("Не вдалося зберегти.");
    });

    it("names the code of the request only for a failure of the server that has one", () => {
        expect(withSupportCode(new ApiError(500, "internal_error", "Помилка.", "", trace), "Помилка.")).toBe(
            `Помилка. Код запиту для підтримки: ${trace}`,
        );
        expect(describeError(new ApiError(503, "database_busy", "Зайнято.", "", trace), "x")).toContain(trace);
        expect(withSupportCode(new ApiError(500, "internal_error", "Помилка."), "Помилка.")).toBe("Помилка.");
        expect(withSupportCode(new ApiError(404, "not_found", "Немає.", "", trace), "Немає.")).toBe("Немає.");
    });

    it("tells why an upload was refused by the malware scan", () => {
        const infected = "Файл містить шкідливий код і не може бути збережений.";
        const unavailable = "Зараз не вдається перевірити файл на шкідливий код, тому його не збережено. Спробуйте ще раз за хвилину.";
        expect(describeError(new ApiError(400, "file_infected", infected, "", trace), "x")).toBe(infected);
        expect(describeError(new ApiError(503, "scanner_unavailable", unavailable, "", trace), "x")).toBe(
            `${unavailable} Код запиту для підтримки: ${trace}`,
        );
    });
});

describe("an answer that ends the sign-in", () => {
    it("is a 401 outside the steps of the sign-in", () => {
        expect(endsSignIn(401, "/api/v1/documents")).toBe(true);
        expect(endsSignIn(401, "/o/ORG/api/v1/documents")).toBe(true);
        expect(endsSignIn(401, "")).toBe(true);
        expect(endsSignIn(403, "/api/v1/documents")).toBe(false);
        expect(endsSignIn(500, "/api/v1/auth/session")).toBe(false);
    });

    it("is never the end of a visit without an account", () => {
        expect(endsSignIn(401, "/api/v1/external-signing/document")).toBe(false);
        expect(endsSignIn(401, "/o/ORG/api/v1/external-signing/eusign/proxy")).toBe(false);
    });

    it("is a 401 of the session and of the confirmation, never of another step", () => {
        expect(endsSignIn(401, "/api/v1/auth/session")).toBe(true);
        expect(endsSignIn(401, "/api/v1/auth/session/activity")).toBe(true);
        expect(endsSignIn(401, "/o/ORG-1/api/v1/auth/step-up")).toBe(true);
        expect(endsSignIn(401, "/api/v1/auth/login")).toBe(false);
        expect(endsSignIn(401, "/api/v1/auth/login/two-factor")).toBe(false);
        expect(endsSignIn(401, "/api/v1/auth/sessions")).toBe(false);
        expect(endsSignIn(401, "/o/ORG/api/v1/auth/activation/code")).toBe(false);
    });
});
