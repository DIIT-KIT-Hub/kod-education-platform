import { HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import { api, onUnauthorized } from "@/shared/api/client";
import { ApiError } from "@/shared/api/problem";
import { captureDownloads } from "@/test/downloads";
import { file, mockApi, problem } from "@/test/server";
import { downloadAnswer, downloadFile, fileNameOf, readFileBytes } from "./download";

describe("fileNameOf", () => {
    it("prefers the UTF-8 name", () => {
        expect(
            fileNameOf(
                "attachment; filename=users.xlsx; filename*=UTF-8''%D0%BA%D0%BE%D1%80%D0%B8%D1%81%D1%82%D1%83%D0%B2%D0%B0%D1%87%D1%96.xlsx",
            ),
        ).toBe("користувачі.xlsx");
    });

    it("reads a quoted and a plain name", () => {
        expect(fileNameOf('attachment; filename="users list.csv"')).toBe("users list.csv");
        expect(fileNameOf("attachment; filename=users.csv")).toBe("users.csv");
    });

    it("falls back to the plain name when the UTF-8 one is broken", () => {
        expect(fileNameOf("attachment; filename=users.csv; filename*=UTF-8''%E0%A4%A")).toBe("users.csv");
    });

    it("gives null without a name", () => {
        expect(fileNameOf(null)).toBeNull();
        expect(fileNameOf("attachment")).toBeNull();
        expect(fileNameOf('attachment; filename=""')).toBeNull();
    });
});

describe("readFileBytes", () => {
    it("gives the bytes and saves nothing", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7"));

        const bytes = await readFileBytes("/api/v1/documents/d1/file");

        expect(new TextDecoder().decode(bytes)).toBe("%PDF-1.7");
        expect(saved).toEqual([]);
    });

    it("stops with its signal", async () => {
        const reading = new AbortController();
        reading.abort();

        await expect(readFileBytes("/api/v1/documents/d1/file", reading.signal)).rejects.toMatchObject({ name: "AbortError" });
    });
});

describe("downloadFile", () => {
    it("saves the file under the server's name and removes the temporary link", async () => {
        const saved = captureDownloads();
        const calls = mockApi("get", "/api/v1/user-exports", () => file("users-20261109.xlsx", "content"));

        const name = await downloadFile("/api/v1/user-exports?format=Xlsx", "users.xlsx");

        expect(name).toBe("users-20261109.xlsx");
        expect(calls[0]?.query.get("format")).toBe("Xlsx");
        expect(saved).toEqual([{ name: "users-20261109.xlsx", href: expect.stringMatching(/^blob:/) as unknown }]);
        expect(document.querySelector("a[download]")).toBeNull();
    });

    it("uses the given name when the server sends none", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/user-exports", () => new HttpResponse("content"));

        expect(await downloadFile("/api/v1/user-exports?format=Csv", "users.csv")).toBe("users.csv");
        expect(saved.map(({ name }) => name)).toEqual(["users.csv"]);
    });

    it("fails with the server's problem and saves nothing", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/user-exports", () => problem(403, "forbidden", "Недостатньо прав."));

        const failure = await downloadFile("/api/v1/user-exports?format=Csv", "users.csv").catch((error: unknown) => error);

        expect(failure).toBeInstanceOf(ApiError);
        expect(failure).toMatchObject({ status: 403, code: "forbidden", detail: "Недостатньо прав.", path: "/api/v1/user-exports" });
        expect(saved).toEqual([]);
    });

    it("fails without a message when the answer has no problem body", async () => {
        captureDownloads();
        mockApi("get", "/api/v1/user-exports", 502);

        await expect(downloadFile("/api/v1/user-exports", "users.csv")).rejects.toMatchObject({ status: 502, detail: "" });
    });

    it("reports a sign-in that ended, like every call of the API client", async () => {
        captureDownloads();
        mockApi("get", "/api/v1/user-exports", 401);
        let ended = 0;
        const stop = onUnauthorized(() => ended++);

        await expect(downloadFile("/api/v1/user-exports", "users.csv")).rejects.toMatchObject({ status: 401 });
        stop();

        expect(ended).toBe(1);
    });
});

describe("downloadAnswer", () => {
    /**
     * Asks for an export whose filter stands in the body.
     * @returns The call.
     */
    function exportHolders() {
        return api.POST("/api/v1/user-exports", { body: { taxNumber: "1234567899", format: "Csv" }, parseAs: "blob" });
    }

    it("saves the file a POST answers with under the server's name", async () => {
        const saved = captureDownloads();
        const calls = mockApi("post", "/api/v1/user-exports", () => file("users-20261109.csv", "content"));

        expect(await downloadAnswer(exportHolders(), "users.csv")).toBe("users-20261109.csv");

        expect(calls[0]?.body).toEqual({ taxNumber: "1234567899", format: "Csv" });
        expect(saved).toEqual([{ name: "users-20261109.csv", href: expect.stringMatching(/^blob:/) as unknown }]);
    });

    it("fails with the server's problem and saves nothing", async () => {
        const saved = captureDownloads();
        mockApi("post", "/api/v1/user-exports", () => problem(403, "forbidden", "Недостатньо прав."));

        await expect(downloadAnswer(exportHolders(), "users.csv")).rejects.toMatchObject({
            status: 403,
            code: "forbidden",
            detail: "Недостатньо прав.",
        });
        expect(saved).toEqual([]);
    });
});
