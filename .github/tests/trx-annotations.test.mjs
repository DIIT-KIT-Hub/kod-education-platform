// The self-test of the annotations of failed tests (node --test .github/tests/trx-annotations.test.mjs): the command
// itself on small TRX reports in a temporary folder (review R7-Z03).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath } from "node:url";

/** The script. */
const script = fileURLToPath(new URL("trx-annotations.mjs", import.meta.url));

/** The folder of the reports, removed at the end. */
const folder = mkdtempSync(join(tmpdir(), "odc-trx-"));
after(() => rmSync(folder, { recursive: true, force: true }));

/**
 * Writes a report and runs the script on it.
 * @param {string} results The `<UnitTestResult>` elements.
 * @param {...string} more Further reports.
 * @returns {string[]} The lines printed.
 */
function annotate(results, ...more) {
    const path = join(folder, "report.trx");
    writeFileSync(path, `<?xml version="1.0"?><TestRun><Results>${results}</Results></TestRun>`);
    const result = spawnSync(process.execPath, [script, path, ...more], { encoding: "utf8" });
    assert.equal(result.status, 0, result.stderr);
    return result.stdout.trimEnd().split("\n");
}

/**
 * A failed test of a report.
 * @param {string} name Its name, as XML.
 * @param {string} message Its message, as XML.
 * @returns {string} The element.
 */
function failed(name, message) {
    return `<UnitTestResult testName="${name}" outcome="Failed"><Output><ErrorInfo><Message>${message}</Message><StackTrace>at A\nat B</StackTrace></ErrorInfo></Output></UnitTestResult>`;
}

describe("the annotations of failed tests", () => {
    it("names only the failed tests, with their message and stack escaped for the workflow command", () => {
        const lines = annotate(`<UnitTestResult testName="Good" outcome="Passed" />${failed("A.B(x: &quot;1, 2&quot;)", "50% &lt;b&gt; &#x41;&amp;lt;")}`);

        assert.deepEqual(lines, ['::error title=Failed%3A A.B(x%3A "1%2C 2")::50%25 <b> A&lt;%0Aat A%0Aat B', "1 failed test(s) in 1 report(s)"]);
    });

    it("says so when a test left no message, and passes a run without failures", () => {
        assert.match(annotate('<UnitTestResult testName="Crash" outcome="Failed" />')[0], /^::error title=Failed%3A Crash::\(no message\)$/u);
        assert.deepEqual(annotate('<UnitTestResult testName="Good" outcome="Passed" />'), ["0 failed test(s) in 1 report(s)"]);
    });

    it("keeps ten failures and counts the rest, and warns of a report that was not written", () => {
        const lines = annotate(Array.from({ length: 12 }, (_, i) => failed(`T${i}`, "x".repeat(3000))).join(""), join(folder, "gone.trx"));

        assert.equal(lines.filter((l) => l.startsWith("::error title=Failed")).length, 10);
        assert.ok(lines.filter((l) => l.startsWith("::error title=Failed")).every((l) => l.length < 1600));
        assert.ok(lines.includes("::error title=More failed tests::2 more failed tests (see the TRX reports)"));
        assert.ok(lines.some((l) => l.startsWith("::warning title=No test report::") && l.includes("gone.trx")));
    });
});
