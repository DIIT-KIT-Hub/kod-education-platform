import { describe, expect, it } from "vitest";
import { jobFileUrl, jobProblemsUrl, pauseAfter } from "./jobsApi";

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
