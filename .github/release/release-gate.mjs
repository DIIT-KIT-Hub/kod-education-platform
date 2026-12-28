// The gate of the release workflow (audit OPS-01): what is released is a commit of develop whose own CI run passed, under
// a tag of the agreed form. The tests are not run again here: the run of the protected branch is the one that had the real
// signing samples and every other check, and its verdict on this very commit is what counts.
//   node .github/release/release-gate.mjs TAG
// Environment: GITHUB_REPOSITORY, GH_TOKEN (actions: read), GITHUB_API_URL. Prints "version=…" and "commit=…" for
// GITHUB_OUTPUT. Exit 1: the tag must not be released; exit 2: it could not be judged.
// Self-test: node --test .github/release/release-gate.test.mjs.
import { execFileSync } from "node:child_process";
import { appendFileSync } from "node:fs";
import { pathToFileURL } from "node:url";

/** The branch releases are cut from (CONTRIBUTING.md, "Releases"). */
export const releaseBranch = "develop";

/**
 * The version a release tag names.
 * @param {string} tag The tag.
 * @returns {string | null} The version, or null for a tag of another form than v<major>.<minor>.<patch>.
 */
export function versionOf(tag) {
    return /^v((?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4})\.(?:0|[1-9]\d{0,4}))$/u.exec(tag)?.[1] ?? null;
}

/**
 * The run of CI that lets a commit be released: a finished, successful one of the release branch's own code (a push to
 * it or a run by hand on it). A pull request's run judged another commit and never saw the real signing samples.
 * @param {{ head_sha: string, head_branch: string, event: string, status: string, conclusion: string | null, html_url: string }[]} runs The runs of ci.yml.
 * @param {string} commit The commit.
 * @returns {{ html_url: string } | null} The run, or null when there is none.
 */
export function passedRun(runs, commit) {
    return (
        runs.find(
            (run) =>
                run.head_sha === commit &&
                run.head_branch === releaseBranch &&
                (run.event === "push" || run.event === "workflow_dispatch") &&
                run.status === "completed" &&
                run.conclusion === "success",
        ) ?? null
    );
}

/**
 * Runs git and returns its output.
 * @param {string[]} args The arguments.
 * @returns {string} The trimmed output.
 */
function git(...args) {
    return execFileSync("git", args, { encoding: "utf8" }).trim();
}

/**
 * Judges the tag.
 * @param {string} tag The tag.
 * @returns {Promise<{ version: string, commit: string }>} What is released.
 * @throws {Error} The tag must not be released (`refused` is set) or could not be judged.
 */
async function judge(tag) {
    /**
     * A refusal.
     * @param {string} message Why.
     * @returns {Error} The error.
     */
    const refuse = (message) => Object.assign(new Error(message), { refused: true });

    const version = versionOf(tag);
    if (version === null) {
        throw refuse(`"${tag}" is no release tag: v<major>.<minor>.<patch>, for example v1.0.0.`);
    }

    // An annotated tag is an object of its own: the commit is what it points at.
    const commit = git("rev-parse", "--verify", `refs/tags/${tag}^{commit}`);
    try {
        git("merge-base", "--is-ancestor", commit, `refs/remotes/origin/${releaseBranch}`);
    } catch (error) {
        if (error.status === 1) {
            throw refuse(`${commit} is no commit of ${releaseBranch}.`);
        }

        throw error;
    }

    const api = process.env.GITHUB_API_URL ?? "https://api.github.com";
    const address = `${api}/repos/${process.env.GITHUB_REPOSITORY}/actions/workflows/ci.yml/runs?head_sha=${commit}&per_page=100`;
    const answer = await fetch(address, {
        headers: { accept: "application/vnd.github+json", authorization: `Bearer ${process.env.GH_TOKEN}` },
    });
    if (!answer.ok) {
        throw new Error(`The runs of CI cannot be read: ${answer.status}.`);
    }

    const run = passedRun((await answer.json()).workflow_runs, commit);
    if (run === null) {
        // A run started by hand judges the head of the branch at that moment, never an older commit (review R7-C07).
        throw refuse(
            `CI has not passed for ${commit} on ${releaseBranch}: wait for its run. If it failed or was cancelled, run that very run again; ` +
                `a run started by hand on the branch judges its head, so it lets this tag pass only while ${commit} is the head — else put the tag on the head.`,
        );
    }

    console.log(`${tag} is ${commit}; CI passed: ${run.html_url}`);
    return { version, commit };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    try {
        const { version, commit } = await judge(process.argv[2] ?? "");
        if (process.env.GITHUB_OUTPUT) {
            appendFileSync(process.env.GITHUB_OUTPUT, `version=${version}\ncommit=${commit}\n`);
        }
    } catch (error) {
        console.log(`::error title=Release::${error.message}`);
        process.exitCode = error.refused ? 1 : 2;
    }
}
