// The gate of the CodeQL job (code scanning is not enabled for this repository, so the results stay in the SARIF
// files): lists every finding and fails on an error-level one or one with a security severity of 7.0 or more, unless
// .github/codeql/accepted.json lists it (a reviewed false positive, with the reason).
//   node .github/codeql/codeql-gate.mjs codeql-results/*.sarif
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const accepted = JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), "accepted.json"), "utf8"));
let blocking = 0;
let total = 0;

for (const file of process.argv.slice(2)) {
    const sarif = JSON.parse(readFileSync(file, "utf8"));
    for (const run of sarif.runs) {
        // A result rarely carries its level: it comes from the rule, which lives in the query pack (an extension).
        const rules = new Map();
        for (const component of [run.tool.driver, ...(run.tool.extensions ?? [])]) {
            for (const rule of component.rules ?? []) {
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
            const reviewed = accepted.some((a) => a.rule === result.ruleId && a.path === path);
            const blocks = !reviewed && (level === "error" || severity >= 7);
            if (blocks) {
                blocking++;
            }

            const mark = reviewed ? "accepted" : blocks ? "BLOCKING" : "note";
            const message = (result.message?.text ?? "").split("\n")[0];
            console.log(`${mark}\t${level}\t${severity || "-"}\t${result.ruleId}\t${path}:${line}\t${message}`);
            if (blocks) {
                console.log(`::error file=${path},line=${line},title=${result.ruleId}::${message}`);
            }
        }
    }
}

console.log(`CodeQL findings: ${total}, blocking: ${blocking}`);
process.exit(blocking > 0 ? 1 : 0);
