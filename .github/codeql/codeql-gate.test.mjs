// The self-test of the CodeQL gate (node --test .github/codeql/codeql-gate.test.mjs): an exception accepts exactly one
// finding — its rule, file, start line and the text of that line — and nothing else of the same rule in the file.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { judge, lineOf, validateAccepted } from "./codeql-gate.mjs";

/** The source the findings point into. */
const sources = {
    "src/a.tsx": "line one\n  <img\n      src={url}\n  />\n      src={other}\n      src={url}\n",
};

/**
 * Reads a file of the fake source.
 * @param {string} path The path.
 * @returns {string | null} The file.
 */
const read = (path) => sources[path] ?? null;

/**
 * A SARIF document with findings of one rule of a security severity that blocks.
 * @param {{ path: string, line: number, fingerprint?: string }[]} findings The findings.
 * @returns {object} The document.
 */
function sarif(findings) {
    return {
        runs: [{
            tool: { driver: { rules: [] }, extensions: [{ rules: [{ id: "js/xss-through-dom", properties: { "security-severity": "7.8" }, defaultConfiguration: { level: "warning" } }] }] },
            results: findings.map((f) => ({
                ruleId: "js/xss-through-dom",
                message: { text: "XSS" },
                locations: [{ physicalLocation: { artifactLocation: { uri: f.path }, region: { startLine: f.line } } }],
                ...(f.fingerprint ? { partialFingerprints: { primaryLocationLineHash: f.fingerprint } } : {}),
            })),
        }],
    };
}

/** The exception of the finding on line 3. */
const exception = { rule: "js/xss-through-dom", path: "src/a.tsx", line: 3, code: "src={url}", reason: "a blob: URL" };

describe("the CodeQL gate", () => {
    it("accepts exactly the finding its exception names", () => {
        const verdict = judge([sarif([{ path: "src/a.tsx", line: 3 }])], validateAccepted([exception]), read);
        assert.equal(verdict.blocking, 0);
        assert.deepEqual(verdict.stale, []);
    });

    it("blocks a finding of the same rule elsewhere in the same file, even on a line of the same text", () => {
        const verdict = judge([sarif([{ path: "src/a.tsx", line: 3 }, { path: "src/a.tsx", line: 5 }, { path: "src/a.tsx", line: 6 }])], validateAccepted([exception]), read);
        assert.equal(verdict.blocking, 2);
        assert.ok(verdict.lines.some((l) => l.includes('"line":5') && l.includes('"code":"src={other}"')));
    });

    it("blocks the finding once its line moved or now says something else", () => {
        const moved = { ...sources, "src/a.tsx": `inserted\n${sources["src/a.tsx"]}` };
        assert.equal(judge([sarif([{ path: "src/a.tsx", line: 4 }])], validateAccepted([exception]), (p) => moved[p] ?? null).blocking, 1);
        const changed = { "src/a.tsx": sources["src/a.tsx"].replace("src={url}", "src={name}") };
        assert.equal(judge([sarif([{ path: "src/a.tsx", line: 3 }])], validateAccepted([exception]), (p) => changed[p] ?? null).blocking, 1);
        assert.equal(judge([sarif([{ path: "src/a.tsx", line: 3 }])], validateAccepted([exception]), () => null).blocking, 1);
    });

    it("matches the fingerprint when the exception has one", () => {
        const pinned = validateAccepted([{ ...exception, fingerprint: "abc:1" }]);
        assert.equal(judge([sarif([{ path: "src/a.tsx", line: 3, fingerprint: "abc:1" }])], pinned, read).blocking, 0);
        assert.equal(judge([sarif([{ path: "src/a.tsx", line: 3, fingerprint: "abd:1" }])], pinned, read).blocking, 1);
    });

    it("reports an exception no finding matched", () => {
        assert.deepEqual(judge([sarif([])], validateAccepted([exception]), read).stale, [0]);
    });

    it("refuses an exception for a whole file or without its reason", () => {
        assert.throws(() => validateAccepted([{ rule: "js/x", path: "src/a.tsx", reason: "why" }]), /line/u);
        assert.throws(() => validateAccepted([{ ...exception, reason: "" }]), /reason/u);
        assert.throws(() => validateAccepted([{ ...exception, code: " src={url}" }]), /trimmed/u);
        assert.throws(() => validateAccepted({}), /array/u);
    });

    it("reads lines counted from one", () => {
        assert.equal(lineOf(read, "src/a.tsx", 3), "src={url}");
        assert.equal(lineOf(read, "src/a.tsx", 99), null);
    });

    it("keeps the repository's own exceptions valid and pointing at the lines they name", () => {
        const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
        const accepted = validateAccepted(JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), "accepted.json"), "utf8")));
        for (const entry of accepted) {
            const text = readFileSync(join(root, entry.path), "utf8");
            assert.equal(lineOf(() => text, entry.path, entry.line), entry.code, `${entry.path}:${entry.line} no longer says ${entry.code}`);
        }
    });
});
