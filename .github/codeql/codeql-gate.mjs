// The gate of the CodeQL job (code scanning is not enabled for this repository, so the results stay in the SARIF
// files): lists every finding and fails on an error-level one or one with a security severity of 7.0 or more, unless
// .github/codeql/accepted.json lists exactly that finding (a reviewed false positive, with the reason).
//   node .github/codeql/codeql-gate.mjs [--source-root DIR] codeql-results/*.sarif
//
// An exception names one finding, never a whole file (review R7-V04):
//   {
//     "rule": "js/xss-through-dom",                       the query's id
//     "path": "src/ODC.Client/src/shared/ui/PhotoPicker.tsx",   the file, as the SARIF names it (from the root)
//     "line": 255,                                        the start line of the finding
//     "code": "src={url}",                                the text of that line, trimmed: the finding is the same
//                                                         only while the line still says this
//     "fingerprint": "…",                                 optional: the SARIF's partialFingerprints.primaryLocationLineHash
//     "reason": "…"                                       why it is no flaw
//   }
// A finding is accepted only when the rule, the path, the start line and the trimmed text of that line in the checked-
// out source (the source root, the current folder by default) all match, and the fingerprint too when the entry has
// one. Another finding of the same rule in the same file, or the same one after its line moved or changed, blocks
// until the exception is reviewed again: the gate prints the entry that would accept it. An exception that matched no
// finding of the run is listed ("stale?": the job of the other language never sees it, or the code changed), and a
// malformed one stops the gate (exit 2). Self-test: node --test .github/codeql/codeql-gate.test.mjs.
import { readFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

/**
 * Checks the exceptions and returns them.
 * @param {unknown} accepted The parsed accepted.json.
 * @returns {{ rule: string, path: string, line: number, code: string, fingerprint?: string, reason: string }[]} The exceptions.
 * @throws {Error} An exception is malformed.
 */
export function validateAccepted(accepted) {
    if (!Array.isArray(accepted)) {
        throw new Error("accepted.json must be an array of exceptions.");
    }

    accepted.forEach((entry, i) => {
        const problems = [];
        for (const key of ["rule", "path", "code", "reason"]) {
            if (typeof entry?.[key] !== "string" || entry[key].trim().length === 0) {
                problems.push(`"${key}" must be a non-empty text`);
            }
        }

        if (!Number.isInteger(entry?.line) || entry.line < 1) {
            problems.push('"line" must be the finding\'s start line (a positive whole number)');
        }

        if (entry?.fingerprint !== undefined && (typeof entry.fingerprint !== "string" || entry.fingerprint.length === 0)) {
            problems.push('"fingerprint" must be a non-empty text when present');
        }

        if (typeof entry?.code === "string" && entry.code !== entry.code.trim()) {
            problems.push('"code" must be the trimmed text of the line');
        }

        if (problems.length > 0) {
            throw new Error(`Exception ${i} of accepted.json: ${problems.join("; ")}.`);
        }
    });
    return accepted;
}

/**
 * The trimmed text of a line of a file of the source.
 * @param {(path: string) => string | null} read Reads a file of the source (null when it cannot).
 * @param {string} path The path.
 * @param {number} line The line, counted from 1.
 * @returns {string | null} The text, or null when the file or the line is not there.
 */
export function lineOf(read, path, line) {
    const text = read(path);
    if (text === null || line < 1) {
        return null;
    }

    const lines = text.split(/\r?\n/u);
    return line <= lines.length ? lines[line - 1].trim() : null;
}

/**
 * The exception that accepts a finding, if any.
 * @param {{ rule: string, path: string, line: number, code: string, fingerprint?: string }[]} accepted The exceptions.
 * @param {{ ruleId: string, path: string, line: number, code: string | null, fingerprint?: string }} finding The finding.
 * @returns {number} The index of the exception, or -1.
 */
export function acceptingIndex(accepted, finding) {
    return accepted.findIndex((a) =>
        a.rule === finding.ruleId
        && a.path === finding.path
        && a.line === finding.line
        && finding.code !== null
        && a.code === finding.code
        && (a.fingerprint === undefined || a.fingerprint === finding.fingerprint));
}

/**
 * Judges the findings of SARIF documents.
 * @param {object[]} documents The SARIF documents.
 * @param {ReturnType<typeof validateAccepted>} accepted The exceptions.
 * @param {(path: string) => string | null} read Reads a file of the source.
 * @returns {{ lines: string[], blocking: number, total: number, stale: number[] }} What to print, the blocking and
 * total numbers of findings and the exceptions that matched nothing.
 */
export function judge(documents, accepted, read) {
    const lines = [];
    const used = new Set();
    let blocking = 0;
    let total = 0;

    for (const sarif of documents) {
        for (const run of sarif.runs ?? []) {
            // A result rarely carries its level: it comes from the rule, which lives in the query pack (an extension).
            const rules = new Map();
            for (const component of [run.tool?.driver, ...(run.tool?.extensions ?? [])]) {
                for (const rule of component?.rules ?? []) {
                    rules.set(rule.id, rule);
                }
            }

            for (const result of run.results ?? []) {
                total++;
                const rule = rules.get(result.ruleId) ?? {};
                const level = result.level ?? rule.defaultConfiguration?.level ?? "warning";
                const severity = Number(rule.properties?.["security-severity"] ?? 0);
                const location = result.locations?.[0]?.physicalLocation;
                const path = location?.artifactLocation?.uri ?? "";
                const line = location?.region?.startLine ?? 0;
                const finding = {
                    ruleId: result.ruleId,
                    path,
                    line,
                    code: lineOf(read, path, line),
                    fingerprint: result.partialFingerprints?.primaryLocationLineHash,
                };
                const index = acceptingIndex(accepted, finding);
                if (index >= 0) {
                    used.add(index);
                }

                const blocks = index < 0 && (level === "error" || severity >= 7);
                if (blocks) {
                    blocking++;
                }

                const mark = index >= 0 ? "accepted" : blocks ? "BLOCKING" : "note";
                const message = (result.message?.text ?? "").split("\n")[0];
                lines.push(`${mark}\t${level}\t${severity || "-"}\t${result.ruleId}\t${path}:${line}\t${message}`);
                if (blocks) {
                    lines.push(`::error file=${path},line=${line},title=${result.ruleId}::${message}`);
                    const entry = { rule: result.ruleId, path, line, code: finding.code ?? "", ...(finding.fingerprint ? { fingerprint: finding.fingerprint } : {}), reason: "…" };
                    lines.push(`  a reviewed false positive is accepted by this entry of .github/codeql/accepted.json: ${JSON.stringify(entry)}`);
                }
            }
        }
    }

    const stale = accepted.map((_, i) => i).filter((i) => !used.has(i));
    return { lines, blocking, total, stale };
}

/**
 * The command line.
 * @param {string[]} args The options and the SARIF files.
 * @returns {number} The exit code.
 */
function main(args) {
    let root = process.cwd();
    const files = [];
    for (let i = 0; i < args.length; i++) {
        if (args[i] === "--source-root") {
            root = resolve(args[++i] ?? ".");
        } else {
            files.push(args[i]);
        }
    }

    let accepted;
    try {
        accepted = validateAccepted(JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), "accepted.json"), "utf8")));
    } catch (error) {
        console.log(`::error title=CodeQL exceptions::${error.message}`);
        return 2;
    }

    const read = (path) => {
        try {
            return readFileSync(join(root, path), "utf8");
        } catch {
            return null;
        }
    };
    const verdict = judge(files.map((f) => JSON.parse(readFileSync(f, "utf8"))), accepted, read);
    for (const line of verdict.lines) {
        console.log(line);
    }

    // Each language's job sees only its own findings, so an exception of the other language is not stale here.
    for (const i of verdict.stale) {
        console.log(`stale?\t${accepted[i].rule}\t${accepted[i].path}:${accepted[i].line}\tno finding of this run matches the exception (another language's job, or the code changed: remove it if so)`);
    }

    console.log(`CodeQL findings: ${verdict.total}, blocking: ${verdict.blocking}`);
    return verdict.blocking > 0 ? 1 : 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    process.exit(main(process.argv.slice(2)));
}
