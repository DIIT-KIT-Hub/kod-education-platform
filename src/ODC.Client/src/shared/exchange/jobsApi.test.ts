import { describe, expect, it } from "vitest";
import { api } from "@/shared/api/client";
import type { BlobAnswer } from "@/shared/lib/download";
import { captureDownloads } from "@/test/downloads";
import type { Schemas } from "@/test/factories";
import { makeJob } from "@/test/jobs";
import { file, json, mockApi, problem } from "@/test/server";
import { inBackground, jobFileUrl, jobProblemsUrl, pauseAfter, receiveExport } from "./jobsApi";

/**
 * Asks for an export whose filter stands in the body.
 * @returns The call.
 */
function askForUsers(): Promise<BlobAnswer> {
    const body: Schemas["UserExportRequestDto"] = { taxNumber: "1234567899", format: "Csv" };
    return api.POST("/api/v1/user-exports", {
        body,
        headers: inBackground,
        parseAs: "blob",
    });
}

describe("receiveExport", () => {
    it("saves the file the server answers with under its name", async () => {
        const saved = captureDownloads();
        const calls = mockApi("post", "/api/v1/user-exports", () => file("users-20261109.csv", "content"));

        expect(await receiveExport(askForUsers(), "users.csv")).toEqual({ fileName: "users-20261109.csv" });

        expect(calls[0]?.body).toEqual({ taxNumber: "1234567899", format: "Csv" });
        expect(calls[0]?.headers.get("Prefer")).toBe("respond-async");
        expect(saved).toEqual([{ name: "users-20261109.csv", href: expect.stringMatching(/^blob:/) as unknown }]);
    });

    it("gives the job of a file that is made in the background and saves nothing", async () => {
        const saved = captureDownloads();
        const job = makeJob({ state: "Queued", canDownload: false });
        mockApi("post", "/api/v1/user-exports", () => json(job, 202));

        expect(await receiveExport(askForUsers(), "users.csv")).toEqual({ job });
        expect(saved).toEqual([]);
    });

    it("fails with the server's problem and saves nothing", async () => {
        const saved = captureDownloads();
        mockApi("post", "/api/v1/user-exports", () => problem(409, "job_limit", "У Вас уже готується кілька файлів."));

        await expect(receiveExport(askForUsers(), "users.csv")).rejects.toMatchObject({
            status: 409,
            code: "job_limit",
            detail: "У Вас уже готується кілька файлів.",
        });
        expect(saved).toEqual([]);
    });
});

describe("pauseAfter", () => {
    it("grows from two seconds to ten and no further", () => {
        expect([0, 1, 2, 3, 4, 5, 6, 50].map(pauseAfter)).toEqual([2_000, 2_000, 4_000, 6_000, 8_000, 10_000, 10_000, 10_000]);
    });
});

describe("the addresses of a job", () => {
    it("lead to its file and to its problems", () => {
        expect(jobFileUrl("job-1")).toBe("/api/v1/jobs/job-1/file");
        expect(jobProblemsUrl("job-1")).toBe("/api/v1/jobs/job-1/problems.xlsx");
    });
});
