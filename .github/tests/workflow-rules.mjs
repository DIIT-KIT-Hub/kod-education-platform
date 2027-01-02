// What every workflow of the repository keeps, and which of its steps are gates nobody may take away (audit OPS-01, OPS-11;
// reviews R7-C01, R7-C04, R7-C05, R7-C07, R7-D02). workflows.test.mjs holds the workflows to it and shows, change by
// change, that a dangerous one is refused.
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

/** The jobs that wait for others, each with the jobs it waits for, in its order; every other job waits for none. */
const jobNeeds = {
    "ci.yml/samples": ["server"],
    "release.yml/build": ["gate"],
    "release.yml/publish": ["gate", "build"],
};

/**
 * Which runs of a workflow wait for one another or cancel one another, in its very words (review R7-D02): a run of a
 * protected branch or a release that another one cancels judges nothing. A workflow not named here has no such rule.
 */
const concurrencies = {
    "ci.yml": {
        "group": "${{ github.event_name == 'pull_request' && format('ci-{0}-{1}', github.workflow, github.ref) || format('ci-{0}-run-{1}', github.workflow, github.run_id) }}",
        "cancel-in-progress": "${{ github.event_name == 'pull_request' }}",
    },
    "iit-provenance.yml": {
        "group": "${{ github.event_name == 'pull_request' && format('iit-{0}', github.ref) || format('iit-run-{0}', github.run_id) }}",
        "cancel-in-progress": "${{ github.event_name == 'pull_request' }}",
    },
    "release.yml": { "group": "release-${{ github.ref }}", "cancel-in-progress": "false" },
};

/**
 * The steps other steps ask about (`steps.<id>.outcome`, `steps.<id>.outputs`), each with a whole line of its script
 * (review R7-D02). A condition that names an identifier no step above it has is never an error for GitHub: its outcome is
 * empty, so the checks behind `== 'success'` are skipped without a word, and an identifier moved to another step answers
 * for that one.
 */
const namedSteps = {
    "ci.yml/server": {
        build_unit: "dotnet build tests/UnitTests.slnf -c Release -p:SkipClientBuild=true",
        build_integration: "dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Release -p:SkipClientBuild=true",
        build_processing: "dotnet build services/processing/ODC.Processing.slnx -c Release",
        build_gateway: "dotnet build services/gateway/ODC.Gateway.slnx -c Release",
    },
    "ci.yml/client": { install: "pnpm install --frozen-lockfile" },
    "release.yml/gate": { gate: "node .github/release/release-gate.mjs \"$TAG\"" },
    "release.yml/build": { pack: "echo \"sha256=$(sha256sum \"odc-v$VERSION.sha256\" | cut -d' ' -f1)\" >> \"$GITHUB_OUTPUT\"" },
};

/** What an action is given (`with`) wherever `actionOptions` names nothing else for the job. */
const usualOptions = {
    "actions/checkout": { "persist-credentials": "false" },
    "actions/setup-dotnet": { "global-json-file": "global.json" },
    "actions/setup-node": { "node-version": "24", "package-manager-cache": "false" },
};

/** The whole history with its tags: the base of a change and the releases among its ancestors are read from it. */
const wholeHistory = { "persist-credentials": "false", "fetch-depth": "0", "fetch-tags": "true" };

/**
 * What the other uses of an action are given: per job and action, every use in the order of its steps, in its very words
 * (review R7-D02). An option decides what a gate sees — the history a comparison reads, the commit a release is built
 * from, the folder the findings are written to, the artifact one job hands the next — so another value, one more use or
 * one fewer is refused; a deliberate change is made here too.
 */
const actionOptions = {
    "ci.yml/server": {
        "actions/upload-artifact": [
            { "name": "document-tests", "path": "tests/Modules/ODC.Modules.Documents.UnitTests/bin/Release/net11.0", "if-no-files-found": "error", "retention-days": "1" },
            { "name": "server-test-results", "path": "TestResults/**/*.trx\nTestResults/**/coverage.cobertura.xml" },
        ],
    },
    "ci.yml/samples": { "actions/download-artifact": [{ "name": "document-tests", "path": "${{ env.TESTS }}" }] },
    "ci.yml/migrations": { "actions/checkout": [wholeHistory] },
    "ci.yml/e2e": {
        "actions/upload-artifact": [
            { "name": "e2e-results", "path": "src/ODC.Client/playwright-report\nsrc/ODC.Client/test-results\nsrc/ODC.Client/e2e-server.log\nsrc/ODC.Client/e2e/.state/logs" },
        ],
    },
    "ci.yml/codeql": {
        "github/codeql-action/init": [{ "languages": "${{ matrix.language }}", "build-mode": "${{ matrix.language == 'csharp' && 'manual' || 'none' }}", "queries": "security-extended" }],
        "github/codeql-action/analyze": [{ "upload": "never", "upload-database": "false", "output": "codeql-results" }],
        "actions/upload-artifact": [{ "name": "codeql-${{ matrix.language }}.sarif", "path": "codeql-results" }],
    },
    "iit-provenance.yml/provenance": {
        "actions/upload-artifact": [{ "name": "iit-sources", "path": "${{ runner.temp }}/iit-sources\n!${{ runner.temp }}/iit-sources/*.zip", "if-no-files-found": "ignore" }],
    },
    "release.yml/gate": { "actions/checkout": [wholeHistory] },
    "release.yml/build": {
        "actions/checkout": [{ "persist-credentials": "false", "ref": "${{ needs.gate.outputs.commit }}" }],
        "actions/upload-artifact": [{ "name": "release", "path": "${{ runner.temp }}/release", "if-no-files-found": "error" }],
    },
    "release.yml/publish": {
        "actions/download-artifact": [{ "name": "release", "path": "release" }],
        "actions/attest": [
            { "subject-path": "release/odc-${{ env.TAG }}.tar.gz" },
            { "subject-path": "release/odc-${{ env.TAG }}.tar.gz", "sbom-path": "release/odc-${{ env.TAG }}.cdx.json" },
        ],
    },
};

/**
 * The lines that compare the tag's commit with the one the gate judged and the build packed, right before the release is
 * created (review R7-C07): a tag moved since its gate would give the release another source than its files have. Between
 * the comparison and `exit 1` stands the line that says so.
 */
const tagCheck = {
    asks: "tagged=\"$(gh api \"repos/$GH_REPO/commits/tags/$TAG\" --jq .sha)\"",
    compares: "if [ \"$tagged\" != \"$COMMIT\" ]; then",
};

/** The variables of the job that publishes a release, in their very words. */
const publishVariables = {
    TAG: "v${{ needs.gate.outputs.version }}",
    GH_REPO: "${{ github.repository }}",
    WORKFLOW: "${{ github.repository }}/.github/workflows/release.yml",
    COMMIT: "${{ needs.gate.outputs.commit }}",
};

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

/** The list of vulnerable packages of the cabinet's solution and of each service's, and the search in it. */
const packageLists = {
    cabinet: "dotnet list OrganizationalDocumentsCabinet.slnx package --vulnerable --include-transitive | tee vulnerable.txt",
    processing: "dotnet list services/processing/ODC.Processing.slnx package --vulnerable --include-transitive | tee -a vulnerable.txt",
    gateway: "dotnet list services/gateway/ODC.Gateway.slnx package --vulnerable --include-transitive | tee -a vulnerable.txt",
    search: "! grep -q \"has the following vulnerable packages\" vulnerable.txt",
};

/**
 * The step that chooses the base of a change, whole: another base — the change itself, for one — has nothing to compare
 * with, and the gate behind it passes (review round 14, R7-E03).
 */
const migrationBase = [
    "set -euo pipefail",
    "if [ \"$EVENT\" = \"pull_request\" ]; then",
    "base=$(git rev-parse \"HEAD^1\")",
    "elif [ \"$EVENT\" = \"push\" ] && [ -n \"$BEFORE\" ] && [ \"$BEFORE\" != \"0000000000000000000000000000000000000000\" ]; then",
    "git cat-file -e \"$BEFORE^{commit}\" 2>/dev/null || git fetch --no-tags --quiet origin \"$BEFORE\" || {",
    "echo \"::error title=Migration list::The previous head $BEFORE of this branch cannot be fetched: the transition cannot be judged.\"",
    "exit 1",
    "}",
    "base=\"$BEFORE\"",
    "else",
    "base=$(git merge-base HEAD \"origin/$DEFAULT_BRANCH\")",
    "fi",
    "node .github/migrations/migration-list-gate.mjs \"$base\" HEAD",
];

/** The one command that may write variables for the later steps: it names the kinds of the samples it unpacked. */
const writesVariables = "node tools/SigningSamples/archive.mjs unpack --require --github-env \"$GITHUB_ENV\"";

/** Variables that change what a program of a later command runs. */
const refusedVariables = ["BASH_ENV", "ENV", "PATH", "LD_PRELOAD", "NODE_OPTIONS", "DOTNET_STARTUP_HOOKS", "GIT_SSH_COMMAND"];

const built = "${{ !cancelled() && steps.build_unit.outcome == 'success' }}";
const installed = "${{ !cancelled() && steps.install.outcome == 'success' }}";
const trusted = "${{ env.ODC_TRUSTED_RUN == 'true' }}";
const coverage = "--coverage --coverage-settings \"$GITHUB_WORKSPACE/.github/coverage/coverage.settings.xml\" --coverage-output-format cobertura --coverage-output coverage.cobertura.xml";

/** Every project of the solution filter, as the steps that go through them list it (review R7-F07). */
const eachProject = "for folder in $(node -p 'JSON.parse(require(\"fs\").readFileSync(\"tests/UnitTests.slnf\", \"utf8\")).solution.projects.map((p) => require(\"path\").posix.dirname(p)).join(\" \")'); do";

/** The run of one project's unit tests. */
const unitTest = `LD_LIBRARY_PATH="$GITHUB_WORKSPACE/$folder/bin/Release/net11.0/iit" dotnet test "$folder" -c Release --no-build --results-directory "TestResults/unit/$(basename "$folder")" --report-trx ${coverage} || status=1`;

/** The step of the unit tests, whole: another list of projects, or a loop that ends early, would leave tests unrun without a word. */
const unitTests = ["status=0", eachProject, unitTest, "done", 'exit "$status"'];

/** The two gates of the coverage. */
const coverageGates = [
    'node .github/coverage/coverage-gate.mjs --label server --lines 90 --branches 80 --exclude "$GENERATED" $REPORTS || status=1',
    'node .github/coverage/coverage-gate.mjs --label domain --lines 96 --branches 90 --include "/Modules/**/Domain/" $REPORTS || status=1',
];

/** The step of the coverage, whole: the reports it reads are those of the same projects. */
const coverageStep = ["status=0", "REPORTS=TestResults/integration/coverage.cobertura.xml", eachProject, 'REPORTS="$REPORTS TestResults/unit/$(basename "$folder")/coverage.cobertura.xml"', "done", ...coverageGates, 'exit "$status"'];

/**
 * The gates: the job, a whole line of the step's script (continued lines joined; a pattern where a part of it changes with
 * every update), the step's condition, if it has one, and the variables the line reads from the workflow (`variables`: the
 * step's, the job's or the workflow's `env`, in their very words; the script only reads them). Where the lines around it
 * decide what the gate sees, `script` holds every line of the step (review R7-E03).
 * A gate taken away, changed, made to run on another condition or given another value fails the self-test; a deliberate
 * change is made here too.
 */
export const gates = [
    { job: "ci.yml/server", line: "node .github/dotnet/runtime-gate.mjs 11.0.1" },
    { job: "ci.yml/server", line: "dotnet build tests/UnitTests.slnf -c Release -p:SkipClientBuild=true" },
    { job: "ci.yml/server", line: "dotnet ef migrations has-pending-model-changes --project src/ODC.Web --configuration Release --no-build --context MasterDbContext || status=1", condition: "${{ !cancelled() && (steps.build_unit.outcome == 'success' || steps.build_integration.outcome == 'success') }}" },
    { job: "ci.yml/server", line: "dotnet ef migrations has-pending-model-changes --project src/ODC.Web --configuration Release --no-build --context OrganizationDbContext || status=1", condition: "${{ !cancelled() && (steps.build_unit.outcome == 'success' || steps.build_integration.outcome == 'success') }}" },
    { job: "ci.yml/server", line: unitTest, condition: built, script: unitTests },
    { job: "ci.yml/server", line: namedSteps["ci.yml/server"].build_integration, condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' }}" },
    { job: "ci.yml/server", line: `dotnet test tests/ODC.IntegrationTests -c Release --no-build --results-directory TestResults/integration --report-trx ${coverage}`, condition: "${{ !cancelled() && steps.build_integration.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "dotnet build services/processing/ODC.Processing.slnx -c Release", condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' }}" },
    { job: "ci.yml/server", line: "dotnet test services/processing/tests/ODC.Processing.Tests -c Release --no-build --results-directory TestResults/processing --report-trx", condition: "${{ !cancelled() && steps.build_processing.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "dotnet build services/gateway/ODC.Gateway.slnx -c Release", condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' }}" },
    { job: "ci.yml/server", line: "dotnet test services/gateway/tests/ODC.Gateway.Tests -c Release --no-build --results-directory TestResults/gateway --report-trx", condition: "${{ !cancelled() && steps.build_gateway.outcome == 'success' }}" },
    { job: "ci.yml/server", line: "JAVA_HOME=\"$JAVA_HOME_21_X64\" mvn -B -C -ntp -s services/validation/settings.xml -f services/validation/pom.xml verify", condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' }}" },
    { job: "ci.yml/server", line: coverageGates[0], script: coverageStep, condition: "${{ !cancelled() && steps.build_unit.outcome == 'success' && steps.build_integration.outcome == 'success' }}", variables: { GENERATED: "/obj/|/Migrations/|.g.cs$|/tests/" } },
    { job: "ci.yml/server", line: coverageGates[1], script: coverageStep, condition: "${{ !cancelled() && steps.build_unit.outcome == 'success' && steps.build_integration.outcome == 'success' }}" },
    { job: "ci.yml/server", line: packageLists.search, condition: "${{ !cancelled() && steps.build_unit.outcome != 'skipped' && steps.build_integration.outcome != 'skipped' }}", script: ["set -euo pipefail", packageLists.cabinet, packageLists.processing, packageLists.gateway, packageLists.search] },
    { job: "ci.yml/samples", line: writesVariables },
    { job: "ci.yml/samples", line: "sudo sysctl -q -w kernel.yama.ptrace_scope=2", condition: trusted },
    { job: "ci.yml/samples", line: "dotnet \"$TESTS/ODC.Modules.Documents.UnitTests.dll\" --results-directory TestResults/samples --report-trx --filter-class ODC.Modules.Documents.UnitTests.Signing.SignatureSampleTests ODC.Modules.Documents.UnitTests.Signing.DstuSampleTests", condition: trusted, variables: { TESTS: "tests/Modules/ODC.Modules.Documents.UnitTests/bin/Release/net11.0" } },
    { job: "ci.yml/samples", line: "pnpm vitest run src/shared/signing/pdfRealSamples.test.ts", condition: "${{ !cancelled() && env.ODC_TRUSTED_RUN == 'true' && env.ODC_SIGNING_SAMPLES != '' }}" },
    { job: "ci.yml/deployment", line: /^docker run --rm --network none .* nginx -t$/ },
    { job: "ci.yml/deployment", line: "systemd-analyze security --offline=true --threshold=40 --no-pager deploy/odc.service deploy/odc-auth.service deploy/odc-worker.service" },
    { job: "ci.yml/deployment", line: "shellcheck deploy/odc-command" },
    // Every file begins with its own space, so a line is read in one way only (review R7-D01: with the space optional at
    // the end of a file the pattern tried every split of a long line, in exponential time).
    { job: "ci.yml/migrations", line: /^node --test(?: \.github\/[\w/.-]+\.test\.mjs)+$/ },
    { job: "ci.yml/migrations", line: migrationBase.at(-1), script: migrationBase, variables: { EVENT: "${{ github.event_name }}", BEFORE: "${{ github.event.before }}", DEFAULT_BRANCH: "${{ github.event.repository.default_branch }}" } },
    { job: "ci.yml/client", line: namedSteps["ci.yml/client"].install },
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
    { job: "release.yml/gate", line: "node .github/release/release-gate.mjs \"$TAG\"", variables: { TAG: "${{ github.ref_name }}" } },
    { job: "release.yml/build", line: "node .github/dotnet/runtime-gate.mjs 11.0.1" },
    { job: "release.yml/publish", line: "echo \"$EXPECTED odc-$TAG.sha256\" | sha256sum --check --strict", variables: { EXPECTED: "${{ needs.build.outputs.sha256 }}", TAG: publishVariables.TAG } },
    { job: "release.yml/publish", line: tagCheck.asks, variables: { GH_REPO: publishVariables.GH_REPO, TAG: publishVariables.TAG } },
    { job: "release.yml/publish", line: tagCheck.compares, variables: { COMMIT: publishVariables.COMMIT } },
    { job: "release.yml/publish", line: "gh attestation verify \"downloaded/odc-$TAG.tar.gz\" --repo \"$GH_REPO\" --signer-workflow \"$WORKFLOW\" --source-ref \"refs/tags/$TAG\" --deny-self-hosted-runners --predicate-type \"$predicate\"", variables: { GH_REPO: publishVariables.GH_REPO, TAG: publishVariables.TAG, WORKFLOW: publishVariables.WORKFLOW } },
    {
        job: "vulnerabilities.yml/nuget",
        line: packageLists.search,
        script: [
            "set -euo pipefail",
            "dotnet restore OrganizationalDocumentsCabinet.slnx -p:NuGetAudit=false",
            packageLists.cabinet,
            "dotnet restore services/processing/ODC.Processing.slnx -p:NuGetAudit=false",
            packageLists.processing,
            "dotnet restore services/gateway/ODC.Gateway.slnx -p:NuGetAudit=false",
            packageLists.gateway,
            packageLists.search,
        ],
    },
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

    // A download run without anybody having seen it: into a shell or an interpreter, or as the text of a command. A
    // variable's name holds no "=", so an assignment is read in one way only (review R7-D01).
    const interpreter = "(?:sudo (?:-\\S+ )*)?(?:env (?:[^\\s=]+=\\S* )*)?(?:\\S*/)?(?:(?:ba|da|z|k)?sh|node|python3?|perl|ruby|pwsh|php)\\b";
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

    // Without pipefail a pipe ends as its last command does, and what failed before it is not seen.
    if (/(?<!\|)\|(?!\|)/.test(text) && !commands.includes("set -euo pipefail")) {
        problems.push("pipes without set -euo pipefail");
    }

    // What a step writes there every later step runs with: a program before the real one, an option of the tools.
    if (commands.some(command => /\bGITHUB_(?:ENV|PATH)\b|_runner_file_commands/.test(command) && command !== writesVariables)) {
        problems.push("changes the variables or the programs of the later steps (GITHUB_ENV, GITHUB_PATH)");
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
    for (const key of ["uses", "secrets", "container", "continue-on-error", "concurrency"].filter(key => key in job)) {
        problems.push(`has ${key}`);
    }

    if ([job.needs ?? []].flat().join() !== (jobNeeds[name] ?? []).join()) {
        problems.push(`needs other jobs than the rules name: ${JSON.stringify(job.needs ?? null)}`);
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

    return [...problems, ...namedStepProblems(name, job), ...optionProblems(name, job)];
}

/**
 * The steps an expression asks about: `steps.<id>` and `steps['<id>']`; null for a form that names none (`steps.*`,
 * `steps[x]`, the whole `steps`), which the rules do not follow.
 * @param {unknown} part A step, or the outputs of a job.
 * @returns {(string | null)[]} The identifiers.
 */
function stepsAskedBy(part) {
    // An `if` is an expression without the braces too; elsewhere only what stands between them is one.
    const expressions = textsOf(part).flatMap(({ path, text }) => path.endsWith("/if") ? [text] : text.match(/\$\{\{[^]*?\}\}/g) ?? []);
    return expressions.flatMap(expression => [...expression.matchAll(/\bsteps\b(?:\s*\.\s*([\w-]+)|\s*\[\s*'([^']*)'\s*\])?/gi)].map(match => match[1] ?? match[2] ?? null));
}

/**
 * What is wrong with the identifiers of a job's steps (review R7-D02): whatever asks about a step asks about one that
 * stands above it, and an identifier stands on the step the rules name for it.
 * @param {string} name The workflow's file and the job.
 * @param {Record<string, any>} job The job.
 * @returns {string[]} The problems.
 */
function namedStepProblems(name, job) {
    const problems = [];
    const expected = namedSteps[name] ?? {};
    const above = new Map();
    for (const step of Array.isArray(job.steps) ? job.steps : []) {
        for (const id of new Set(stepsAskedBy(step))) {
            if (id === null) {
                problems.push("asks about its steps in a form the rules do not read");
            } else if (!above.has(id)) {
                problems.push(`asks about the step ${id}, which no step above the asking one is: the answer is empty, and what waits for it is skipped`);
            }
        }

        if (step.id === undefined) {
            continue;
        }

        if (above.has(step.id) || !Object.hasOwn(expected, step.id)) {
            problems.push(above.has(step.id) ? `names two steps ${step.id}` : `names a step ${step.id}, which the rules do not know`);
        }

        above.set(step.id, step);
    }

    for (const id of new Set(stepsAskedBy(job.outputs))) {
        if (id === null || !above.has(id)) {
            problems.push(id === null ? "its outputs ask about its steps in a form the rules do not read" : `its outputs ask about the step ${id}, which is none of its steps`);
        }
    }

    for (const [id, line] of Object.entries(expected)) {
        if (!commandsOf(above.get(id)?.run ?? "").includes(line)) {
            problems.push(`the step ${id} is not the one that runs: ${line}`);
        }
    }

    return problems;
}

/**
 * What is wrong with the options (`with`) a job gives its actions (review R7-D02).
 * @param {string} name The workflow's file and the job.
 * @param {Record<string, any>} job The job.
 * @returns {string[]} The problems.
 */
function optionProblems(name, job) {
    const given = new Map();
    for (const step of (Array.isArray(job.steps) ? job.steps : []).filter(step => typeof step.uses === "string")) {
        const action = step.uses.split("@")[0];
        given.set(action, [...given.get(action) ?? [], step.with]);
    }

    const named = actionOptions[name] ?? {};
    const problems = Object.keys(named).filter(action => !given.has(action)).map(action => `does not use ${action}, which the rules name for it`);
    for (const [action, options] of given) {
        const expected = named[action] ?? (Object.hasOwn(usualOptions, action) ? options.map(() => usualOptions[action]) : []);
        if (options.length !== expected.length || options.some((option, index) => !same(option, expected[index]))) {
            problems.push(`gives ${action} other options (with) than the rules name, or uses it another number of times`);
        }
    }

    return problems;
}

/**
 * What is wrong with the job that publishes a release (review R7-C07): right before the release is created, the commit
 * the tag names now is compared with the one the gate judged and the build packed.
 * @param {Record<string, any>} job The job.
 * @returns {string[]} The problems.
 */
function publishProblems(job) {
    const commands = (Array.isArray(job?.steps) ? job.steps : []).flatMap(step => commandsOf(step.run ?? ""));
    const asked = commands.indexOf(tagCheck.asks);
    const refusal = commands[asked + 2] ?? "";
    const compared = asked >= 0
        && commands[asked + 1] === tagCheck.compares
        && /^echo "::error [^"`]*"$/.test(refusal) && !refusal.includes("$(")
        && commands[asked + 3] === "exit 1"
        && commands[asked + 4] === "fi";
    return compared && commands.findIndex(command => command.startsWith("gh release ")) === asked + 5 && commands[asked + 5].startsWith("gh release create ")
        ? []
        : ["does not compare the commit the tag names with the one the gate judged right before it creates the release"];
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

    if (Object.hasOwn(concurrencies, name) ? !same(workflow.concurrency, concurrencies[name]) : workflow.concurrency !== undefined) {
        problems.push(`${name}: its concurrency is not what the rules name: ${JSON.stringify(workflow.concurrency ?? null)}`);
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

    if (name === "release.yml") {
        problems.push(...publishProblems(workflow.jobs?.publish).map(problem => `${name}/publish: ${problem}`));
    }

    // A secret by any way of naming it (secrets.X, secrets['X'], toJSON(secrets)), and the token of the run.
    for (const { path, text } of textsOf(workflow)) {
        // The files behind GITHUB_ENV and GITHUB_PATH under another name.
        if (/\$\{\{[^]*?\bgithub\s*\.\s*(?:env|path)\b[^]*?\}\}/i.test(text)) {
            problems.push(`${name}${path}: names the files that change the later steps`);
        }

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
        const job = workflow.jobs?.[gate.job.slice(name.length + 1)];
        const steps = Array.isArray(job?.steps) ? job.steps : [];
        const holding = steps.filter(step => typeof step.run === "string" && commandsOf(step.run).some(line => typeof gate.line === "string" ? line === gate.line : gate.line.test(line)));
        const step = holding.find(step => step.if === gate.condition);
        if (holding.length === 0) {
            problems.push(`${gate.job}: the gate is gone: ${gate.line}`);
        } else if (!step) {
            problems.push(`${gate.job}: the gate runs on another condition (${holding[0].if ?? "none"}): ${gate.line}`);
        } else {
            if (gate.script && commandsOf(step.run).join("\n") !== gate.script.join("\n")) {
                problems.push(`${gate.job}: the script around the gate is not the one the rules name: ${gate.line}`);
            }

            problems.push(...givenProblems(gate.variables, { ...workflow.env, ...job.env, ...step.env }, step.run).map(problem => `${gate.job}: the gate ${problem}: ${gate.line}`));
        }
    }

    return problems;
}

/**
 * What is wrong with the variables a gate's line reads (review R7-D02): each has the very value the rules name, given by
 * the workflow (`env` of the step, the job or the workflow), and the step's script only reads it.
 * @param {Record<string, string> | undefined} expected The variables of the gate with their values.
 * @param {Record<string, unknown>} given The variables the step runs with.
 * @param {string} script The step's script.
 * @returns {string[]} The problems.
 */
function givenProblems(expected, given, script) {
    const text = commandsOf(script).join("\n");
    return Object.entries(expected ?? {}).flatMap(([variable, value]) => {
        const read = text.replaceAll(`\${${variable}}`, "").replace(new RegExp(`\\$${variable}\\b`, "g"), "");
        const problems = given[variable] === value ? [] : [`is given another ${variable} than the rules name (${JSON.stringify(given[variable] ?? null)})`];
        return new RegExp(`\\b${variable}\\b`).test(read) ? [...problems, `runs in a script that sets ${variable} itself`] : problems;
    });
}
