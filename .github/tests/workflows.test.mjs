// The rules the workflows and the settings of the package managers keep (audit OPS-01, OPS-06, OPS-07, OPS-11). They are
// read as text, line by line: a self-test installs no YAML parser. Run: node --test .github/tests/workflows.test.mjs
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const read = path => readFileSync(join(root, path), "utf8").replaceAll("\r\n", "\n");
const folder = ".github/workflows";
const workflows = new Map(readdirSync(join(root, folder)).map(name => [name, read(`${folder}/${name}`)]));

/**
 * The jobs of a workflow: each by its identifier with its text, comments left out.
 * @param {string} text The workflow.
 * @returns {Map<string, string>} The jobs.
 */
function jobsOf(text) {
    const jobs = new Map();
    let current = null;
    for (const line of text.slice(text.indexOf("\njobs:\n") + 7).split("\n")) {
        const name = /^ {2}([\w-]+):\s*$/.exec(line)?.[1];
        if (name) {
            current = name;
            jobs.set(name, "");
        } else if (current && !/^\s*#/.test(line)) {
            jobs.set(current, `${jobs.get(current)}${line}\n`);
        }
    }

    return jobs;
}

test("every action is pinned by the hash of its commit", () => {
    for (const [name, text] of workflows) {
        for (const [, action] of text.matchAll(/^\s*(?:- )?uses:\s*(\S+)/gm)) {
            assert.match(action, /^[\w./-]+@[0-9a-f]{40}$/, `${name}: ${action}`);
        }
    }
});

test("every workflow names its permissions, and nothing may write but a release's last job", () => {
    for (const [name, text] of workflows) {
        assert.match(text, /^permissions:/m, name);
        for (const [job, body] of jobsOf(text)) {
            if (/:\s*write\b/.test(body)) {
                assert.ok((name === "release.yml" && job === "publish") || /security-events: write/.test(body), `${name}: ${job}`);
            }
        }

        assert.doesNotMatch(text, /pull_request_target/, name);
    }
});

test("a job that holds a secret or a right to publish builds nothing", () => {
    const holders = [];
    for (const [name, text] of workflows) {
        for (const [job, body] of jobsOf(text)) {
            if (/\$\{\{[^}]*secrets\.|id-token: write/.test(body)) {
                holders.push(`${name}/${job}`);
                assert.match(body, /^ {4}environment:/m, `${name}: ${job} names no environment`);
                assert.doesNotMatch(body, /\bdotnet (?:build|publish|restore|run|tool|pack|ef)\b|\bpnpm (?:build|run|dlx|exec)\b|\bnpx\b/, `${name}: ${job} builds`);
            }
        }
    }

    assert.deepEqual(holders.sort(), ["ci.yml/samples", "release.yml/publish"]);
});

test("only the step that unpacks the signing samples gets their key", () => {
    const steps = jobsOf(workflows.get("ci.yml")).get("samples").split(/^ {6}- /m).filter(step => step.includes("secrets."));
    assert.equal(steps.length, 1);
    assert.match(steps[0], /archive\.mjs unpack --require/);
});

test("images are pinned by digest, and PostgreSQL is a version with the fixes", () => {
    const oldest = { 16: 16, 17: 12, 18: 7, 19: 0 };
    const images = [...workflows.values()].flatMap(text => [...text.matchAll(/\b((?:postgres|nginx):\S+)/g)].map(match => match[1]));
    assert.ok(images.length >= 3);
    for (const image of images) {
        assert.match(image, /^[\w.-]+:\d+\.\d+[\w.-]*@sha256:[0-9a-f]{64}$/, image);
        const [, major, minor] = /:(\d+)\.(\d+)/.exec(image).map(Number);
        if (image.startsWith("postgres:")) {
            assert.ok(major > 19 || minor >= oldest[major], image);
            assert.ok(workflows.get("ci.yml").includes(`postgresql-client-${major}`), `no pg_dump of version ${major}`);
        }
    }
});

test("the packages are compared with the advisories every day", () => {
    const text = workflows.get("vulnerabilities.yml");
    assert.match(text, /^ {2}schedule:\n {4}- cron: "\d+ \d+ \* \* \*"/m);
    assert.match(text, /--vulnerable --include-transitive/);
    assert.match(text, /pnpm audit --prod/);
});

test("a release is built from locked packages and verified before it is published", () => {
    const jobs = jobsOf(workflows.get("release.yml"));
    assert.match(jobs.get("build"), /needs: gate/);
    assert.doesNotMatch(jobs.get("build"), /actions\/cache|(?<!-)\bcache:/);
    const publish = jobs.get("publish");
    assert.ok(publish.indexOf("gh attestation verify") > 0);
    assert.ok(publish.indexOf("gh attestation verify") < publish.indexOf("--draft=false"));
});

test("the operator's guide installs a verified release, never a build of the server", () => {
    const guide = read("docs/DEPLOYMENT.md");
    assert.doesNotMatch(guide, /dotnet publish[^\n`]*-o \/opt\/odc[`\s/]/);
    assert.match(guide, /gh attestation verify/);
    assert.match(guide, /--source-ref refs\/tags\/v\$VERSION/);
});

test("the client's packages wait three days, and pnpm itself is pinned by its hash", () => {
    const settings = read("src/ODC.Client/pnpm-workspace.yaml");
    assert.ok(Number(/^minimumReleaseAge: (\d+)$/m.exec(settings)?.[1]) >= 4320);
    assert.match(settings, /^trustPolicy: no-downgrade$/m);
    const excluded = /^minimumReleaseAgeExclude:(.*)\n((?: {2}- .*\n)*)/m.exec(settings);
    assert.ok(excluded);
    for (const line of excluded[2].split("\n").filter(Boolean)) {
        assert.match(line, /^ {2}- ["']?(?:@[\w.-]+\/)?[\w.-]+@\d+\.\d+\.\d+["']?$/, "an exception names one exact version");
    }

    assert.match(JSON.parse(read("src/ODC.Client/package.json")).packageManager, /^pnpm@\d+\.\d+\.\d+\+sha512\.[0-9a-f]{128}$/);
});
