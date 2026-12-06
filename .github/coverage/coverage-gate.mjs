// The coverage gate of the CI: merges the Cobertura reports of several test runs (Microsoft.Testing.Extensions.CodeCoverage:
// the server's assemblies each run loaded) line by line — a line or a branch counts as covered when any run covered it —
// and fails when the line or branch coverage of the files it looks at falls below the minimum.
//
//   node .github/coverage/coverage-gate.mjs [--lines N] [--branches N] [--include REGEX] [--exclude REGEX]
//                                           [--label TEXT] <coverage.cobertura.xml>...
//
// --include / --exclude match the source file's path (forward slashes), e.g. --include "/Modules/[^/]+/Domain/".
import { appendFileSync, readFileSync } from "node:fs";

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
            options[arg.slice(2)] = new RegExp(args[++i]);
        } else if (arg === "--label") {
            options.label = args[++i];
        } else {
            options.files.push(arg);
        }
    }

    if (options.files.length === 0 || !Number.isFinite(options.lines) || !Number.isFinite(options.branches)) {
        console.error("usage: coverage-gate.mjs [--lines N] [--branches N] [--include REGEX] [--exclude REGEX] [--label TEXT] <report>...");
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
        const xml = readFileSync(file, "utf8");
        if (!/<coverage\b/.test(xml)) {
            console.error(`${file}: not a Cobertura report`);
            process.exit(2);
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

const options = parseArguments();
const selected = [...mergeReports(options.files).values()].filter(
    (line) => (!options.include || options.include.test(line.path)) && (!options.exclude || !options.exclude.test(line.path)),
);
if (selected.length === 0) {
    console.error(`${options.label}: no lines matched`);
    process.exit(2);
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
    console.error(`${summary} — below the minimum`);
    process.exit(1);
}

console.log(summary);
