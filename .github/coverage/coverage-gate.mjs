// The coverage gate of the CI: reads the Cobertura report of a test run (Microsoft.Testing.Extensions.CodeCoverage:
// the server's assemblies the run loaded) and fails when the line coverage falls below the minimum given for that run.
//
//   node .github/coverage/coverage-gate.mjs <coverage.cobertura.xml> <minimum line coverage in percent> [<label>]
import { appendFileSync, readFileSync } from "node:fs";

const [file, minimumText, label = file] = process.argv.slice(2);
const minimum = Number(minimumText);
if (!file || !Number.isFinite(minimum)) {
    console.error("usage: coverage-gate.mjs <coverage.cobertura.xml> <minimum percent> [label]");
    process.exit(2);
}

const xml = readFileSync(file, "utf8");
const root = /<coverage\b([^>]*)>/.exec(xml);
const attribute = (name) => Number(new RegExp(`\\b${name}="([0-9.]+)"`).exec(root?.[1] ?? "")?.[1]);
const covered = attribute("lines-covered");
const valid = attribute("lines-valid");
if (!root || !Number.isFinite(covered) || !Number.isFinite(valid) || valid === 0) {
    console.error(`${label}: not a Cobertura report with line counts`);
    process.exit(2);
}

const percent = (100 * covered) / valid;
const summary = `${label}: ${percent.toFixed(1)} % of ${valid} lines covered (minimum ${minimum} %)`;
if (process.env.GITHUB_STEP_SUMMARY) {
    appendFileSync(process.env.GITHUB_STEP_SUMMARY, `- ${summary}\n`);
}

if (percent < minimum) {
    console.error(`${summary} — below the minimum`);
    process.exit(1);
}

console.log(summary);
