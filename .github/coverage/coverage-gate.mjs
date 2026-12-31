// The coverage gate of the CI: merges the Cobertura reports of several test runs (Microsoft.Testing.Extensions.CodeCoverage:
// the server's assemblies each run loaded) line by line — a line or a branch counts as covered when any run covered it —
// and fails when the line or branch coverage of the files it looks at falls below the minimum.
//
//   node .github/coverage/coverage-gate.mjs [--lines N] [--branches N] [--include PATTERN] [--exclude PATTERN]
//                                           [--label TEXT] <coverage.cobertura.xml>...
//
// --include / --exclude match the source file's path (forward slashes) with simple patterns, never a regular expression
// built from the command line: alternatives separated by "|", each found anywhere in the path; "*" stands for any
// characters but "/", "**" for any characters, and a final "$" anchors the alternative at the end, e.g.
// --include "/Modules/**/Domain/", --exclude "/obj/|.g.cs$".
import { appendFileSync, existsSync, readFileSync } from "node:fs";

/**
 * Whether the parts of an alternative follow each other in a path from a position on.
 * @param {string} path The path.
 * @param {{ text: string, deep: boolean }[]} parts The literal parts of the alternative; `deep` tells whether the gap
 *     before a part was "**" (any characters) rather than "*" (no "/").
 * @param {number} index The part to place.
 * @param {number} at Where the previous part ended.
 * @param {boolean} end Whether the last part must end the path.
 * @returns {boolean} True when the rest fits.
 */
function fits(path, parts, index, at, end) {
    if (index === parts.length) {
        return !end || at === path.length;
    }

    const { text, deep } = parts[index];
    for (let position = path.indexOf(text, at); position !== -1; position = path.indexOf(text, position + 1)) {
        // The first part may stand anywhere; a "*" between two parts covers no "/".
        if (index > 0 && !deep && path.slice(at, position).includes("/")) {
            break;
        }

        if (fits(path, parts, index + 1, position + text.length, end)) {
            return true;
        }
    }

    return false;
}

/**
 * Builds the test of a --include / --exclude pattern.
 * @param {string} pattern The pattern (see the comment at the top).
 * @returns {(path: string) => boolean} Whether a path matches.
 */
function matcherOf(pattern) {
    const alternatives = pattern
        .split("|")
        .filter((alternative) => alternative.length > 0)
        .map((alternative) => {
            const end = alternative.endsWith("$");
            const pieces = (end ? alternative.slice(0, -1) : alternative).split("**");
            const parts = pieces.flatMap((piece, i) => piece.split("*").map((text, j) => ({ text, deep: i > 0 && j === 0 })));
            return { end, parts };
        });
    return (path) => alternatives.some(({ end, parts }) => fits(path, parts, 0, 0, end));
}

/**
 * Reads the options and the report files from the command line.
 * @returns The options.
 */
function parseArguments() {
    const options = { lines: 0, branches: 0, include: null, exclude: null, label: "coverage", files: [] };
    const args = process.argv.slice(2);
    for (let i = 0; i < args.length; i++) {
        const arg = args[i];
        if (arg === "--lines" || arg === "--branches") {
            options[arg.slice(2)] = Number(args[++i]);
        } else if (arg === "--include" || arg === "--exclude") {
            options[arg.slice(2)] = matcherOf(args[++i] ?? "");
        } else if (arg === "--label") {
            options.label = args[++i];
        } else {
            options.files.push(arg);
        }
    }

    if (options.files.length === 0 || !Number.isFinite(options.lines) || !Number.isFinite(options.branches)) {
        console.error("usage: coverage-gate.mjs [--lines N] [--branches N] [--include PATTERN] [--exclude PATTERN] [--label TEXT] <report>...");
        process.exit(2);
    }

    return options;
}

/**
 * Merges the line and branch hits of every report: per file and line, the best of the runs.
 * @param files The Cobertura reports.
 * @returns A map of "file:line" to { hit, covered, branches }.
 */
function mergeReports(files) {
    const lines = new Map();
    for (const file of files) {
        // CI runs the gate after failed tests too (review R7-Y01): a failed test still writes the run's report, but a
        // run that crashed (or never started) writes none, and coverage merged without it would say nothing true.
        if (!existsSync(file)) {
            fail(`${file}: missing — the test run that writes it ended before writing its report (see that step)`, 2);
        }

        const xml = readFileSync(file, "utf8");
        if (!/<coverage\b/.test(xml)) {
            fail(`${file}: not a Cobertura report`, 2);
        }

        // A class lists its lines twice (in its methods and in its own <lines>): only the class's own list is read.
        for (const [, attributes, body] of xml.matchAll(/<class\b([^>]*)>([\s\S]*?)<\/class>/g)) {
            const path = (/\bfilename="([^"]*)"/.exec(attributes)?.[1] ?? "").replaceAll("\\", "/");
            const own = body.replace(/<methods>[\s\S]*?<\/methods>/, "");
            for (const [line] of own.matchAll(/<line\b[^>]*\/?>/g)) {
                const number = /\bnumber="(\d+)"/.exec(line)?.[1];
                const hits = Number(/\bhits="(\d+)"/.exec(line)?.[1] ?? 0);
                const condition = /\bcondition-coverage="[^"(]*\((\d+)\/(\d+)\)"/.exec(line);
                const key = `${path}:${number}`;
                const known = lines.get(key) ?? { path, hit: false, covered: 0, branches: 0 };
                known.hit ||= hits > 0;
                if (condition) {
                    known.covered = Math.max(known.covered, Number(condition[1]));
                    known.branches = Math.max(known.branches, Number(condition[2]));
                }

                lines.set(key, known);
            }
        }
    }

    return lines;
}

/**
 * Ends the gate: says why in the log and, on the build server, as an annotation of the run, which is read without signing in
 * (review R7-F06).
 * @param {string} reason Why.
 * @param {number} code The exit code.
 * @returns {never}
 */
function fail(reason, code) {
    console.error(reason);
    if (process.env.GITHUB_ACTIONS === "true") {
        console.log(`::error title=Coverage::${reason.replace(/%/g, "%25").replace(/\r/g, "%0D").replace(/\n/g, "%0A")}`);
    }

    process.exit(code);
}

const options = parseArguments();
const selected = [...mergeReports(options.files).values()].filter(
    (line) => (!options.include || options.include(line.path)) && (!options.exclude || !options.exclude(line.path)),
);
if (selected.length === 0) {
    fail(`${options.label}: no lines matched`, 2);
}

const linePercent = (100 * selected.filter((line) => line.hit).length) / selected.length;
const branches = selected.reduce((sum, line) => sum + line.branches, 0);
const branchPercent = branches === 0 ? 100 : (100 * selected.reduce((sum, line) => sum + line.covered, 0)) / branches;
const summary =
    `${options.label}: lines ${linePercent.toFixed(1)} % of ${selected.length} (minimum ${options.lines} %), ` +
    `branches ${branchPercent.toFixed(1)} % of ${branches} (minimum ${options.branches} %)`;
if (process.env.GITHUB_STEP_SUMMARY) {
    appendFileSync(process.env.GITHUB_STEP_SUMMARY, `- ${summary}\n`);
}

if (linePercent < options.lines || branchPercent < options.branches) {
    fail(`${summary} — below the minimum`, 1);
}

console.log(summary);
