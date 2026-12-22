// Self-test of the release gate. Run: node --test .github/release/release-gate.test.mjs
import assert from "node:assert/strict";
import { test } from "node:test";
import { passedRun, versionOf } from "./release-gate.mjs";

const commit = "a".repeat(40);
const passed = {
    head_sha: commit,
    head_branch: "develop",
    event: "push",
    status: "completed",
    conclusion: "success",
    html_url: "https://example.org/run/1",
};

test("only v<major>.<minor>.<patch> is a release", () => {
    assert.equal(versionOf("v1.0.0"), "1.0.0");
    assert.equal(versionOf("v12.3.45"), "12.3.45");
    for (const tag of ["1.0.0", "v1.0", "v1.0.0-rc.1", "v01.0.0", "v1.0.0\nv2.0.0", "v1.0.0; rm -rf /", "v", ""]) {
        assert.equal(versionOf(tag), null, tag);
    }
});

test("a successful run of develop's own code on the very commit releases it", () => {
    assert.equal(passedRun([passed], commit), passed);
    assert.ok(passedRun([{ ...passed, conclusion: "failure" }, { ...passed, event: "workflow_dispatch" }], commit));
});

test("no other run does", () => {
    for (const change of [
        { head_sha: "b".repeat(40) },
        { head_branch: "feature/x" },
        { event: "pull_request" },
        { event: "pull_request_target" },
        { status: "in_progress", conclusion: null },
        { conclusion: "failure" },
        { conclusion: "cancelled" },
    ]) {
        assert.equal(passedRun([{ ...passed, ...change }], commit), null, JSON.stringify(change));
    }

    assert.equal(passedRun([], commit), null);
});
