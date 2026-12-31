// The self-test of the coverage gate (node --test .github/coverage/coverage-gate.test.mjs): the command itself on small
// Cobertura reports in a temporary folder (review R7-Z03).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, describe, it } from "node:test";
import { fileURLToPath } from "node:url";

/** The gate. */
const gate = fileURLToPath(new URL("coverage-gate.mjs", import.meta.url));

/** The folder of the reports, removed at the end. */
const folder = mkdtempSync(join(tmpdir(), "odc-coverage-"));
after(() => rmSync(folder, { recursive: true, force: true }));

/**
 * Writes a report. Each class lists its lines twice, as Cobertura does.
 * @param {string} name The file's name.
 * @param {Record<string, string[]>} classes The `<line>` elements of each source file.
 * @returns {string} The report's path.
 */
function report(name, classes) {
    const path = join(folder, name);
    const body = Object.entries(classes).map(([file, lines]) => `<class name="C" filename="${file}"><methods><method name="M"><lines>${lines.join("")}</lines></method></methods><lines>${lines.join("")}</lines></class>`);
    writeFileSync(path, `<?xml version="1.0"?><coverage line-rate="0"><packages><package><classes>${body.join("")}</classes></package></packages></coverage>`);
    return path;
}

/**
 * A `<line>` element.
 * @param {number} number The line.
 * @param {number} hits Its hits.
 * @param {string} [condition] Its branches, e.g. `1/2`.
 * @returns {string} The element.
 */
function line(number, hits, condition) {
    return `<line number="${number}" hits="${hits}" branch="${condition ? "True" : "False"}"${condition ? ` condition-coverage="50% (${condition})"` : ""} />`;
}

/**
 * Runs the gate.
 * @param {...string} args Its arguments.
 * @returns {{ status: number | null, output: string, summary: string }} The exit code, the output and the run's summary.
 */
function run(...args) {
    const summary = join(folder, "summary.md");
    writeFileSync(summary, "");
    const result = spawnSync(process.execPath, [gate, ...args], { encoding: "utf8", env: { ...process.env, GITHUB_ACTIONS: "true", GITHUB_STEP_SUMMARY: summary } });
    return { status: result.status, output: `${result.stdout}${result.stderr}`, summary: readFileSync(summary, "utf8") };
}

describe("the coverage gate", () => {
    const unit = report("unit.xml", {
        "/w/src/Modules/A/Domain/X.cs": [line(1, 1), line(2, 0), line(3, 2, "1/2"), line(4, 0)],
        "C:\\w\\src\\Modules\\A\\obj\\Y.g.cs": [line(1, 0)],
    });
    const integration = report("integration.xml", { "/w/src/Modules/A/Domain/X.cs": [line(1, 0), line(2, 1), line(3, 1, "1/2"), line(4, 0)], "/w/src/B.cs": [line(1, 0)] });

    it("counts a line any run covered once, and leaves the excluded files out", () => {
        const one = run("--label", "unit", "--exclude", "/obj/|.g.cs$", unit);
        assert.equal(one.status, 0, one.output);
        assert.match(one.summary, /^- unit: lines 50\.0 % of 4 \(minimum 0 %\), branches 50\.0 % of 2/u);

        assert.match(run("--include", "/Modules/**/Domain/", unit, integration).output, /lines 75\.0 % of 4/u);
        assert.match(run("--include", "/src/*.cs$", unit, integration).output, /lines 0\.0 % of 1 /u);
        assert.match(run(unit, integration).output, /lines 50\.0 % of 6/u);
    });

    it("fails below either minimum and still writes what it measured", () => {
        assert.equal(run("--lines", "75", "--branches", "50", "--include", "/Domain/", unit, integration).status, 0);
        for (const minimum of [["--lines", "76"], ["--branches", "51"]]) {
            const verdict = run(...minimum, "--include", "/Domain/", unit, integration);
            assert.equal(verdict.status, 1, verdict.output);
            assert.match(verdict.output, /below the minimum/u);
            assert.match(verdict.output, /^::error title=Coverage::.*lines 75\.0 %25 .*below the minimum$/mu);
            assert.match(verdict.summary, /lines 75\.0 %/u);
        }
    });

    it("never passes on a report that is missing, is none or covers nothing asked about", () => {
        const other = join(folder, "other.xml");
        writeFileSync(other, "<html />");
        const missing = run(unit, join(folder, "gone.xml"));
        assert.equal(missing.status, 2);
        assert.match(missing.output, /gone\.xml: missing/u);
        assert.match(missing.output, /^::error title=Coverage::.*gone\.xml: missing/mu);
        assert.equal(run(other).status, 2);
        assert.equal(run("--include", "/Nowhere/", unit).status, 2);
        assert.equal(run("--lines", "many", unit).status, 2);
        assert.equal(run().status, 2);
    });
});
