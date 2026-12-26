// What every workflow of the repository keeps, and which of its steps are gates nobody may take away (audit OPS-01, OPS-11;
// reviews R7-C01, R7-C04, R7-C05). workflows.test.mjs holds the workflows to it and shows, change by change, that a
// dangerous one is refused.
//
// The workflows are read by a small reader of our own (a self-test installs no YAML parser), which reads only the plain
// form they are written in — block mappings and lists, one-line lists, quoted and plain texts, block texts — and refuses
// everything else: an inline mapping, an anchor, a quoted or repeated key could say what a rule does not see.

/** The events that may start a workflow: none of them runs a stranger's code beside a secret or a right to write. */
const allowedTriggers = ["push", "pull_request", "workflow_dispatch", "schedule"];

/** The publishers whose actions the workflows use; each is pinned by its commit too. */
const allowedActions = /^(?:actions\/[\w.-]+|github\/codeql-action\/[\w-]+)@[0-9a-f]{40}$/;

/** What the last job of a release may write: the release, and the attestations of its files. */
const publishPermissions = { "contents": "write", "id-token": "write", "attestations": "write" };

/** The condition of a run of a protected branch's own code (the job "samples"). */
const protectedRun = "(github.event_name == 'push' || github.event_name == 'workflow_dispatch') && (github.ref == 'refs/heads/develop' || github.ref == 'refs/heads/KOD/full-refactoring')";

/** The jobs that enter an environment, each with its very words. */
const environments = {
    "ci.yml/samples": `\${{ ${protectedRun} && 'signing-samples' || '' }}`,
    "release.yml/publish": "release",
};

/** The only two values that may name a secret, in the step that unpacks the samples. */
const samplesSecrets = {
    SIGNING_SAMPLES_KEY: "${{ env.ODC_TRUSTED_RUN == 'true' && secrets.SIGNING_SAMPLES_KEY || '' }}",
    KEY_REACHES_THIS_RUN: "${{ secrets.SIGNING_SAMPLES_KEY != '' }}",
};

/** The jobs whose steps may use the run's own token. */
const tokenJobs = ["release.yml/gate", "release.yml/publish"];

/** The jobs that run on a condition; every other job always runs. */
const jobConditions = { "ci.yml/samples": "${{ !cancelled() }}" };

/**
 * The broker of the server's tests: a virtual host of theirs alone, on the job's own service (without the address the tests
 * fail, and at another one they would delete somebody's queues). The words are no secret: the service ends with the job.
 */
const testBroker = {
    job: "ci.yml/server",
    address: "amqp://odc-ci:odc-ci-only@localhost:5672/odc-tests",
    image: /^rabbitmq:\d+\.\d+\.\d+@sha256:[0-9a-f]{64}$/,
    variables: { RABBITMQ_DEFAULT_USER: "odc-ci", RABBITMQ_DEFAULT_PASS: "odc-ci-only", RABBITMQ_DEFAULT_VHOST: "odc-tests" },
};

/** Variables that change what a program of a later command runs. */
const refusedVariables = ["BASH_ENV", "ENV", "PATH", "LD_PRELOAD", "NODE_OPTIONS", "DOTNET_STARTUP_HOOKS", "GIT_SSH_COMMAND"];

const built = "${{ !cancelled() && steps.build_unit.outcome == 'success' }}";
const installed = "${{ !cancelled() && steps.install.outcome == 'success' }}";
const trusted = "${{ env.ODC_TRUSTED_RUN == 'true' }}";
const coverage = "--coverage --coverage-settings \"$GITHUB_WORKSPACE/.github/coverage/coverage.settings.xml\" --coverage-output-format cobertura --coverage-output coverage.cobertura.xml";

/**
 * The gates: the job, a whole line of the step's script (continued lines joined; a pattern where a part of it changes with
 * every update) and the step's condition, if it has one.
 * A gate taken away, changed, or made to run on another condition fails the self-test; a deliberate change is made here too.
 */
export const gates = [
    { job: "ci.yml/server", line: "node .github/dotnet/runtime-gate.mjs 11.0.1" },
    { job: "ci.yml/server", line: "dotnet build tests/UnitTests.slnf -c Release -p:SkipClientBuild=true" },
    { job: "ci.yml/server", line: "dotnet ef migrations has-pending-model-changes --project src/ODC.Web --configuration Release --no-build --context MasterDbContext || status=1", condition: "${{ !cancelled() && (steps.build_unit.outcome == 'success' || steps.build_integration.outcome == 'success') }}" },
    { job: "ci.yml/server", line: "dotnet ef migrations has-pending-model-changes --project src/ODC.Web --configuration Release --no-build --context OrganizationDbContext || status=1", condition: "${{ !cancelled() && (steps.build_unit.outcome == 'success' || steps.build_integration.outcome == 'success') }}" },
    { job: "ci.yml/server", line: `LD_LIBRARY_PATH="$GITHUB_WORKSPACE/$folder/bin/Release/net11.0/iit" dotnet test "$folder" -c Release --no-build --results-directory "TestResults/unit/$(basename "$folder")" --report-trx ${coverage} || status=1`, condition: built },
    { job: "ci.yml/server", line: `dotnet test tests/ODC.IntegrationTests -c Release --no-build --results-directory TestResults/integration --report-trx ${coverage}`, condition: "${{ !cancelled() && steps.build_integration.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "dotnet build services/processing/ODC.Processing.slnx -c Release", condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' }}" },
    { job: "ci.yml/server", line: "dotnet test services/processing/tests/ODC.Processing.Tests -c Release --no-build --results-directory TestResults/processing --report-trx", condition: "${{ !cancelled() && steps.build_processing.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "node .github/coverage/coverage-gate.mjs --label server --lines 90 --branches 80 --exclude \"$GENERATED\" $REPORTS || status=1", condition: "${{ !cancelled() && steps.build_unit.outcome == 'success' && steps.build_integration.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "node .github/coverage/coverage-gate.mjs --label domain --lines 96 --branches 90 --include \"/Modules/**/Domain/\" $REPORTS || status=1", condition: "${{ !cancelled() && steps.build_unit.outcome == 'success' && steps.build_integration.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "! grep -q \"has the following vulnerable packages\" vulnerable.txt", condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' && steps.build_integration.outcome != 'skipped' }}" },
    { job: "ci.yml/samples", line: "node tools/SigningSamples/archive.mjs unpack --require --github-env \"$GITHUB_ENV\"" },
    { job: "ci.yml/samples", line: "sudo sysctl -q -w kernel.yama.ptrace_scope=2", condition: trusted },
    { job: "ci.yml/samples", line: "dotnet \"$TESTS/ODC.Modules.Documents.UnitTests.dll\" --results-directory TestResults/samples --report-trx --filter-class ODC.Modules.Documents.UnitTests.Signing.SignatureSampleTests ODC.Modules.Documents.UnitTests.Signing.DstuSampleTests", condition: trusted },
    { job: "ci.yml/samples", line: "pnpm vitest run src/shared/signing/pdfRealSamples.test.ts", condition: "${{ !cancelled() && env.ODC_TRUSTED_RUN == 'true' && env.ODC_SIGNING_SAMPLES != '' }}" },
    { job: "ci.yml/deployment", line: /^docker run --rm --network none .* nginx -t$/ },
    { job: "ci.yml/deployment", line: "systemd-analyze security --offline=true --threshold=40 --no-pager deploy/odc.service deploy/odc-auth.service deploy/odc-worker.service" },
    { job: "ci.yml/deployment", line: "shellcheck deploy/odc-command" },
    { job: "ci.yml/migrations", line: /^node --test (?:\.github\/[\w/.-]+\.test\.mjs ?)+$/ },
    { job: "ci.yml/migrations", line: "node .github/migrations/migration-list-gate.mjs \"$base\" HEAD" },
    { job: "ci.yml/client", line: "pnpm typecheck" },
    { job: "ci.yml/client", line: "pnpm lint", condition: installed },
    { job: "ci.yml/client", line: "pnpm test:coverage", condition: installed },
    { job: "ci.yml/client", line: "pnpm build", condition: installed },
    { job: "ci.yml/client", line: "pnpm audit --prod --audit-level high", condition: installed },
    { job: "ci.yml/e2e", line: "node .github/dotnet/runtime-gate.mjs 11.0.1" },
    { job: "ci.yml/e2e", line: "pnpm e2e" },
    { job: "ci.yml/codeql", line: "node .github/codeql/codeql-gate.mjs codeql-results/*.sarif" },
    { job: "iit-provenance.yml/provenance", line: "node --test tools/IitProvenance/verify.test.mjs" },
    { job: "iit-provenance.yml/provenance", line: "node tools/IitProvenance/verify.mjs --data --save \"$RUNNER_TEMP/iit-sources\"" },
    { job: "release.yml/gate", line: "node --test .github/release/release-gate.test.mjs .github/release/sbom.test.mjs" },
    { job: "release.yml/gate", line: "node .github/release/release-gate.mjs \"$TAG\"" },
    { job: "release.yml/build", line: "node .github/dotnet/runtime-gate.mjs 11.0.1" },
    { job: "release.yml/publish", line: "echo \"$EXPECTED odc-$TAG.sha256\" | sha256sum --check --strict" },
    { job: "release.yml/publish", line: "gh attestation verify \"downloaded/odc-$TAG.tar.gz\" --repo \"$GH_REPO\" --signer-workflow \"$WORKFLOW\" --source-ref \"refs/tags/$TAG\" --deny-self-hosted-runners --predicate-type \"$predicate\"" },
    { job: "vulnerabilities.yml/nuget", line: "! grep -q \"has the following vulnerable packages\" vulnerable.txt" },
    { job: "vulnerabilities.yml/npm", line: "pnpm audit --prod" },
    { job: "vulnerabilities.yml/npm", line: "pnpm audit --dev --audit-level high", condition: "${{ !cancelled() }}" },
];

/**
 * Reads a workflow written in the plain form this check understands; anything else throws.
 * @param {string} source The file's text.
 * @returns {Record<string, unknown>} Its mappings (objects), lists (arrays) and texts (strings; null for no value).
 */
export function readWorkflow(source) {
    const lines = source.replaceAll("\r\n", "\n").split("\n");
    let at = 0;

    /**
     * Stops at a line this reader does not understand.
     * @param {string} what Why.
     * @returns {never} Nothing.
     */
    function refuse(what) {
        throw new Error(`line ${at + 1}: ${what}: ${lines[at]?.trim() ?? "the end"}`);
    }

    /**
     * The next line with something on it, comments left out.
     * @returns {{ indent: number, content: string } | null} The line, or null at the end.
     */
    function peek() {
        while (at < lines.length && /^\s*(?:#.*)?$/.test(lines[at])) {
            at++;
        }

        if (at >= lines.length) {
            return null;
        }

        const [, spaces, content] = /^( *)(.*)$/.exec(lines[at]);
        return content.startsWith("\t") ? refuse("a tab") : { indent: spaces.length, content };
    }

    /**
     * A text on one line.
     * @param {string} text What stands there.
     * @returns {string} Its value.
     */
    function scalar(text) {
        const quoted = /^("(?:[^"\\]|\\.)*"|'(?:[^']|'')*')\s*(?:\s#.*)?$/.exec(text)?.[1];
        if (quoted) {
            return quoted.startsWith("\"") ? JSON.parse(quoted) : quoted.slice(1, -1).replaceAll("''", "'");
        }

        const plain = text.replace(/\s#.*$/, "").trimEnd();
        if (/^[[\]{}&*!|>%@`"',?]/.test(plain) || /:(?:\s|$)/.test(plain)) {
            refuse("a form this check does not read");
        }

        return plain;
    }

    /**
     * A block text (`|`, `|-`, `>-`).
     * @param {string} header Its header.
     * @param {number} parent The indent of its key.
     * @returns {string} The text.
     */
    function block(header, parent) {
        const kept = [];
        while (at < lines.length && (lines[at].trim() === "" || /^ */.exec(lines[at])[0].length > parent)) {
            kept.push(lines[at]);
            at++;
        }

        const indent = /^ */.exec(kept.find(line => line.trim() !== "") ?? "")[0].length;
        const text = kept.map(line => line.slice(indent)).join("\n").trimEnd();
        return header.startsWith(">") ? text.replaceAll("\n", " ") : text;
    }

    /**
     * The value behind a key.
     * @param {string} rest What stands on the key's line.
     * @param {number} indent The key's indent.
     * @returns {unknown} The value.
     */
    function value(rest, indent) {
        const text = rest.trim();
        if (text === "" || text.startsWith("#")) {
            const next = peek();
            return next && (next.indent > indent || (next.indent === indent && next.content.startsWith("- "))) ? node(next.indent) : null;
        }

        const header = /^([|>]-?)\s*(?:\s#.*)?$/.exec(text)?.[1];
        if (header) {
            return block(header, indent);
        }

        const list = /^\[(.*)\]\s*(?:\s#.*)?$/.exec(text)?.[1];
        return list === undefined ? scalar(text) : list.split(",").map(item => scalar(item.trim()));
    }

    /**
     * A mapping or a list.
     * @param {number} indent Its indent.
     * @returns {unknown} It.
     */
    function node(indent) {
        const list = lines[at].slice(indent).startsWith("- ");
        const items = [];
        const map = {};
        for (let line = peek(); line && line.indent >= indent; line = peek()) {
            if (line.indent > indent || line.content.startsWith("- ") !== list) {
                // A list's end is the next key of the mapping around it, at the same indent.
                if (list && line.indent === indent) {
                    break;
                }

                refuse("an indent this check does not read");
            }

            if (list) {
                const inner = /^- +/.exec(line.content)[0].length;
                if (/^[A-Za-z_][\w-]*:(?:\s|$)/.test(line.content.slice(inner))) {
                    lines[at] = " ".repeat(indent + inner) + line.content.slice(inner);
                    items.push(node(indent + inner));
                } else {
                    items.push(scalar(line.content.slice(inner)));
                    at++;
                }

                continue;
            }

            const pair = /^([A-Za-z_][\w-]*):(?:\s(.*))?$/.exec(line.content);
            if (!pair || Object.hasOwn(map, pair[1])) {
                refuse(pair ? "a key named twice" : "a line this check does not read");
            }

            // The line is read before it is left, so a refusal names it.
            const rest = pair[2] ?? "";
            const single = rest.trim() !== "" && !/^(?:#|[|>]-?\s*(?:\s#.*)?$)/.test(rest.trim());
            if (single) {
                map[pair[1]] = value(rest, indent);
                at++;
            } else {
                at++;
                map[pair[1]] = value(rest, indent);
            }
        }

        return list ? items : map;
    }

    const first = peek();
    if (!first || first.indent !== 0) {
        refuse("no workflow");
    }

    const workflow = node(0);
    return peek() ? refuse("a line this check does not read") : workflow;
}

/**
 * The lines of a script, as the shell reads them: continued ones joined, comments and empty ones left out, every run of
 * spaces one.
 * @param {string} script The script.
 * @returns {string[]} The lines.
 */
export function commandsOf(script) {
    return script.replace(/\\\n\s*/g, " ").split("\n").map(line => line.trim().replace(/\s+/g, " ")).filter(line => line !== "" && !line.startsWith("#"));
}

/**
 * Every text of a part of a workflow with the path to it.
 * @param {unknown} part The part.
 * @param {string} path Its path.
 * @returns {{ path: string, text: string }[]} The texts.
 */
function textsOf(part, path = "") {
    if (typeof part === "string") {
        return [{ path, text: part }];
    }

    return part && typeof part === "object" ? Object.entries(part).flatMap(([key, inner]) => textsOf(inner, `${path}/${key}`)) : [];
}

/**
 * Whether two mappings of texts are the same.
 * @param {unknown} one The first.
 * @param {Record<string, string>} other The second.
 * @returns {boolean} Whether they are.
 */
function same(one, other) {
    return !!one && typeof one === "object" && Object.keys(one).length === Object.keys(other).length && Object.entries(other).every(([key, text]) => one[key] === text);
}

/**
 * What is wrong with a script.
 * @param {string} script The script of a step.
 * @returns {string[]} The problems.
 */
function scriptProblems(script) {
    const problems = [];
    const commands = commandsOf(script);
    const text = commands.join("\n");
    if (script.includes("${{")) {
        problems.push("puts an expression into a script: give it to the script as an environment variable");
    }

    // A download run without anybody having seen it: into a shell or an interpreter, or as the text of a command.
    const interpreter = "(?:sudo (?:-\\S+ )*)?(?:env (?:\\S+=\\S* )*)?(?:\\S*/)?(?:(?:ba|da|z|k)?sh|node|python3?|perl|ruby|pwsh|php)\\b";
    if (new RegExp(`(?<!\\|)\\|&? ?${interpreter}`).test(text) || /(?:\b(?:ba|da|z)?sh|\bsource|\beval|(?:^|\s)\.)\s[^\n]*(?:<\(|\$\(|`)\s*(?:curl|wget)\b/m.test(text)) {
        problems.push("runs what it downloads");
    }

    // Whatever a script downloads itself is checked before it is used: against a pinned hash or a pinned key.
    if (/\b(?:curl|wget)\b/.test(text) && !/\bsha256sum (?:--check|-c)\b/.test(text) && !commands.includes("test \"$primaries\" = \"$expected\"")) {
        problems.push("downloads what nothing checks");
    }

    if (/\|\| ?(?:true|:|exit 0|\/bin\/true)(?=\s|;|$)|(?:^|[;&]\s*)exit 0(?=\s|;|$)|\bset \+(?:e|o errexit)|\bset \+\w*e/m.test(text)) {
        problems.push("hides a failure");
    }

    if (/\|\| status=1/.test(text) && commands.at(-1) !== "exit \"$status\"") {
        problems.push("collects failures and does not end with them");
    }

    // `set -e` does not stop at a negated command, so only as the last one does it decide.
    if (commands.some((command, index) => command.startsWith("! ") && index < commands.length - 1)) {
        problems.push("goes on after a negated command, whose failure stops nothing");
    }

    const containers = text.match(/\bdocker (?:container )?(?:run|pull|create)\b/g)?.length ?? 0;
    if (containers > (text.match(/\s[\w./-]+(?::[\w.-]+)?@sha256:[0-9a-f]{64}(?=\s|$)/gm)?.length ?? 0) || /\bdocker[ -](?:build|buildx|compose|stack)\b/.test(text)) {
        problems.push("runs an image that is not pinned by its digest");
    }

    return problems;
}

/**
 * What is wrong with the environment variables of a workflow, a job or a step.
 * @param {unknown} variables The variables.
 * @returns {string[]} The problems.
 */
function variableProblems(variables) {
    return Object.keys(variables ?? {}).filter(name => refusedVariables.includes(name)).map(name => `sets ${name}, which changes what its commands run`);
}

/**
 * What is wrong with a step.
 * @param {Record<string, any>} step The step.
 * @returns {string[]} The problems.
 */
function stepProblems(step) {
    const problems = variableProblems(step.env);
    if ("continue-on-error" in step) {
        problems.push("continues on an error");
    }

    if ("shell" in step) {
        problems.push("names a shell of its own");
    }

    if (typeof step.run === "string") {
        problems.push(...scriptProblems(step.run));
    }

    if (step.uses === undefined) {
        return problems;
    }

    if (!allowedActions.test(step.uses)) {
        problems.push(`uses ${step.uses}: no action of a known publisher pinned by its commit`);
    }

    const options = step.with ?? {};
    if (step.uses.startsWith("actions/checkout@") && options["persist-credentials"] !== "false") {
        problems.push("checks out and leaves the token in the folder (persist-credentials: false)");
    }

    // A cache is written by one run and read by another: a poisoned one would reach a protected branch or a release.
    if (step.uses.startsWith("actions/cache") || "cache" in options || (step.uses.startsWith("actions/setup-node@") && options["package-manager-cache"] !== "false")) {
        problems.push("uses a cache of packages (setup-node: package-manager-cache: false)");
    }

    return problems;
}

/**
 * What is wrong with a job, but its gates.
 * @param {string} name The workflow's file and the job.
 * @param {Record<string, any>} job The job.
 * @returns {string[]} The problems.
 */
function jobProblems(name, job) {
    const problems = variableProblems(job.env);
    for (const key of ["uses", "secrets", "container", "continue-on-error"].filter(key => key in job)) {
        problems.push(`has ${key}`);
    }

    if (job["runs-on"] !== "ubuntu-latest") {
        problems.push(`runs on ${JSON.stringify(job["runs-on"] ?? null)}, no machine of GitHub's own`);
    }

    if (job.if !== jobConditions[name]) {
        problems.push(`runs on another condition than the rules name: ${job.if ?? "none"}`);
    }

    if (job.environment !== environments[name]) {
        problems.push(`enters another environment than the rules name: ${JSON.stringify(job.environment ?? null)}`);
    }

    if (name === "release.yml/publish") {
        if (!same(job.permissions, publishPermissions)) {
            problems.push("has other permissions than a release needs");
        }
    } else if (job.permissions !== undefined && !(job.permissions && typeof job.permissions === "object" && Object.values(job.permissions).every(right => right === "read" || right === "none"))) {
        problems.push("may write");
    }

    if (job.strategy?.matrix && job.strategy["fail-fast"] !== "false") {
        problems.push("has a matrix whose first failure cancels the others (fail-fast: false)");
    }

    if (job.defaults?.run?.shell !== undefined) {
        problems.push("names a shell of its own");
    }

    for (const service of Object.values(job.services ?? {})) {
        if (!/^[\w./-]+:[\w.-]+@sha256:[0-9a-f]{64}$/.test(service?.image ?? "")) {
            problems.push(`runs the image ${service?.image}, not pinned by its digest`);
        }
    }

    if (name === testBroker.job) {
        const broker = job.services?.rabbitmq;
        if (!testBroker.image.test(broker?.image ?? "") || !same(broker.env, testBroker.variables) || job.env?.ODC_TEST_BROKER !== testBroker.address) {
            problems.push("does not give the tests of the broker a RabbitMQ of their own (the service, its account and virtual host, ODC_TEST_BROKER)");
        }
    }

    for (const [index, step] of (Array.isArray(job.steps) ? job.steps : []).entries()) {
        problems.push(...stepProblems(step).map(problem => `the step "${step.name ?? step.run?.split("\n")[0] ?? step.uses ?? index}" ${problem}`));
    }

    return problems;
}

/**
 * What is wrong with the order of the job that holds the key of the signing samples (review R7-C05): the key reaches one
 * step, which runs the repository's own tool alone, before anything a package wrote is on the machine; then nobody can
 * become root any more, so no later code reads the memory of the runner, which keeps the job's secrets.
 * @param {Record<string, any>} job The job.
 * @returns {string[]} The problems.
 */
function samplesProblems(job) {
    const steps = job?.steps ?? [];
    const find = pattern => steps.findIndex(step => pattern.test(`${step.uses ?? ""}\n${commandsOf(step.run ?? "").join("\n")}`));
    const unpack = find(/archive\.mjs unpack/);
    const locked = find(/kernel\.yama\.ptrace_scope=2/);
    const foreign = find(/actions\/download-artifact|\bpnpm\b|\bcorepack\b|\bnpm\b|\bnpx\b|(?:^|\s)dotnet\s/m);
    const problems = [];
    if (unpack < 0 || locked < unpack || foreign < locked) {
        problems.push("does not unpack the samples, then close the way to root, before anything of the packages comes");
    }

    const programs = commandsOf(steps[unpack]?.run ?? "").filter(command => !/^(?:set -euo pipefail|if \[ [^;]*\]; then|else|fi|exit 1|echo "::(?:error|notice) [^"`$]*")$/.test(command) || command.includes("$("));
    if (programs.length !== 1 || !programs[0].startsWith("node tools/SigningSamples/archive.mjs unpack ")) {
        problems.push("runs something beside the tool that unpacks in the step that holds the key");
    }

    const closing = commandsOf(steps[locked]?.run ?? "").join("\n");
    if (!/rm -f \/etc\/sudoers\.d\/\*/.test(closing) || !/if sudo -n true [^\n]*then/.test(closing) || !/if docker info [^\n]*then/.test(closing)) {
        problems.push("does not take sudo and Docker away, or does not check that they are gone");
    }

    return problems;
}

/**
 * What is wrong with a workflow.
 * @param {string} name Its file name.
 * @param {string} source Its text.
 * @returns {string[]} The problems, each beginning with the place.
 */
export function workflowProblems(name, source) {
    let workflow;
    try {
        workflow = readWorkflow(source);
    } catch (error) {
        return [`${name}: ${error.message}`];
    }

    const problems = [];
    const triggers = workflow.on && typeof workflow.on === "object" && !Array.isArray(workflow.on) ? workflow.on : {};
    if (Object.keys(triggers).length === 0 || Object.keys(triggers).some(trigger => !allowedTriggers.includes(trigger))) {
        problems.push(`${name}: starts on ${JSON.stringify(workflow.on ?? null)}, not only on ${allowedTriggers.join(", ")}`);
    }

    // CI judges every change: a filter would leave the changes it does not name unjudged.
    if (name === "ci.yml" && (triggers.pull_request !== null || !("workflow_dispatch" in triggers) || Object.keys(triggers.push ?? {}).join() !== "branches" || [triggers.push.branches].flat().join() !== "develop,KOD/full-refactoring")) {
        problems.push(`${name}: does not run for every pull request and every push to the protected branches`);
    }

    if (!same(workflow.permissions, { contents: "read" })) {
        problems.push(`${name}: its own permissions are not contents: read alone`);
    }

    if (workflow.defaults !== undefined) {
        problems.push(`${name}: has defaults of its own`);
    }

    problems.push(...variableProblems(workflow.env).map(problem => `${name}: ${problem}`));
    for (const [id, job] of Object.entries(workflow.jobs ?? {})) {
        problems.push(...jobProblems(`${name}/${id}`, job ?? {}).map(problem => `${name}/${id}: ${problem}`));
    }

    if (name === "ci.yml") {
        problems.push(...samplesProblems(workflow.jobs?.samples).map(problem => `${name}/samples: ${problem}`));
        const codeql = workflow.jobs?.codeql;
        const analysis = codeql?.steps?.find(step => step.uses?.startsWith("github/codeql-action/init@"));
        if ([codeql?.strategy?.matrix?.language].flat().join() !== "csharp,javascript-typescript,actions" || analysis?.with?.queries !== "security-extended" || analysis.if !== undefined) {
            problems.push(`${name}/codeql: does not analyse the server, the client and the workflows with the extended queries`);
        }
    }

    // A secret by any way of naming it (secrets.X, secrets['X'], toJSON(secrets)), and the token of the run.
    for (const { path, text } of textsOf(workflow)) {
        for (const [expression] of text.matchAll(/\$\{\{[^]*?\}\}/g).filter(match => /\bsecrets\b/i.test(match[0]))) {
            const [, variable] = /^\/jobs\/samples\/steps\/\d+\/env\/(\w+)$/.exec(name === "ci.yml" ? path : "") ?? [];
            if (!variable || samplesSecrets[variable] !== expression || text !== expression) {
                problems.push(`${name}${path}: names a secret`);
            }
        }

        const job = `${name}/${/^\/jobs\/([\w-]+)\//.exec(path)?.[1]}`;
        if (/\$\{\{[^]*?(?:\bgithub\s*\.\s*token\b|\bgithub\s*\[|\(\s*github\s*\))[^]*?\}\}/i.test(text) && !tokenJobs.includes(job)) {
            problems.push(`${name}${path}: hands out the token of the run`);
        }

        // An `if` is an expression without the braces too.
        if (path.endsWith("/if") && /\bsecrets\b/i.test(text)) {
            problems.push(`${name}${path}: names a secret`);
        }
    }

    for (const gate of gates.filter(gate => gate.job.startsWith(`${name}/`))) {
        const steps = workflow.jobs?.[gate.job.slice(name.length + 1)]?.steps ?? [];
        const holding = steps.filter(step => typeof step.run === "string" && commandsOf(step.run).some(line => typeof gate.line === "string" ? line === gate.line : gate.line.test(line)));
        if (holding.length === 0) {
            problems.push(`${gate.job}: the gate is gone: ${gate.line}`);
        } else if (!holding.some(step => step.if === gate.condition)) {
            problems.push(`${gate.job}: the gate runs on another condition (${holding[0].if ?? "none"}): ${gate.line}`);
        }
    }

    return problems;
}
