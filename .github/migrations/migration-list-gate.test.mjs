// The self-test of the migration gate (node --test .github/migrations/migration-list-gate.test.mjs): its rules on plain
// values, and the command itself on trees of a throwaway git repository (git write-tree: no commits, nothing signed).
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { brokenContexts, changedMigrations, entriesOf, expectedFiles, judge, layoutProblems, listHash, migrationFiles, recordedTransitions } from "./migration-list-gate.mjs";

/** The gate's script. */
const gate = join(dirname(fileURLToPath(import.meta.url)), "migration-list-gate.mjs");

/** A released list of two databases. */
const released = "# comment\nMaster|20260101000000_InitialCreate\nOrganization|20260101000001_InitialCreate\n";

/**
 * Migration files as git ls-tree lists them.
 * @param {Record<string, string>} files Path → blob.
 * @returns {Map<string, Map<string, string>>} The files by migration.
 */
function filesOf(files) {
    return migrationFiles(Object.entries(files).map(([path, blob]) => `100644 blob ${blob}\t${path}`).join("\n"));
}

/** The files of the released list: exactly its migrations' two files each and both model snapshots. */
const releasedFiles = {
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "a1",
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs": "a2",
    "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "s1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "b1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs": "b2",
    "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "s2",
};

/**
 * A tree listing as git ls-tree -r prints it.
 * @param {Record<string, string>} files Path → blob.
 * @returns {string} The listing.
 */
function listingOf(files) {
    return Object.entries(files).map(([path, blob]) => `100644 blob ${blob}\t${path}`).join("\n");
}

describe("the rules", () => {
    it("reads entries without comments and hashes them one per line", () => {
        assert.deepEqual(entriesOf(released), ["Master|20260101000000_InitialCreate", "Organization|20260101000001_InitialCreate"]);
        assert.equal(listHash(["a", "b"]), listHash(entriesOf("# x\r\na\r\n\r\nb")));
        assert.notEqual(listHash(["a", "b"]), listHash(["b", "a"]));
    });

    it("allows appending and refuses removing, renaming and reordering per database", () => {
        const was = entriesOf(released);
        assert.deepEqual(brokenContexts(was, [...was, "Master|20260102000000_Next"]), []);
        assert.deepEqual(brokenContexts(was, [was[1], was[0]]), []);
        assert.deepEqual(brokenContexts(was, [was[1]]), ["Master"]);
        assert.deepEqual(brokenContexts(was, ["Master|20260101000000_Renamed", was[1]]), ["Master"]);
        assert.deepEqual(brokenContexts([...was, "Master|20260102000000_Next"], [...was, "Master|20260103000000_Other", "Master|20260102000000_Next"]), ["Master"]);
    });

    it("reads transitions, not states, and ignores a pair of equal hashes", () => {
        const a = "a".repeat(64);
        const b = "b".repeat(64);
        const transitions = recordedTransitions(`| x | \`${a}\` → \`${b}\` | y |\n${b} -> ${b}\nonly ${a}`);
        assert.deepEqual([...transitions], [`${a}→${b}`]);
    });

    it("finds edited, moved, removed and added files of released migrations and leaves the snapshot out", () => {
        const before = filesOf(releasedFiles);
        assert.equal(before.size, 2);
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate"], before, filesOf(releasedFiles)), []);
        const after = filesOf({
            ...releasedFiles,
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "changed",
            "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "s2",
        });
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate", "20260101000001_InitialCreate"], before, after), ["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs was changed"]);

        const moved = { ...releasedFiles };
        delete moved["src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs"];
        moved["src/ODC.Web/Migrations/Other/20260101000001_InitialCreate.Designer.cs"] = "b2";
        assert.equal(changedMigrations(["20260101000001_InitialCreate"], before, filesOf(moved)).length, 2);
    });

    it("judges a transition: appended passes, an unrecorded squash or edit fails, a recorded transition passes", () => {
        const files = filesOf(releasedFiles);
        const appended = `${released}Master|20260102000000_Next\n`;
        assert.equal(judge({ baseList: released, headList: appended, record: "", baseFiles: files, headFiles: files }).ok, true);

        const squashed = "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n";
        const refused = judge({ baseList: released, headList: squashed, record: "", baseFiles: files, headFiles: files });
        assert.equal(refused.ok, false);
        assert.match(refused.message, new RegExp(`\`${refused.from}\` → \`${refused.to}\``, "u"));

        // Only the very transition passes: the state alone (the old format of the record) does not.
        assert.equal(judge({ baseList: released, headList: squashed, record: `\`${refused.to}\``, baseFiles: files, headFiles: files }).ok, false);
        assert.equal(judge({ baseList: released, headList: squashed, record: `\`${refused.from}\` → \`${refused.to}\``, baseFiles: files, headFiles: files }).ok, true);

        // Going back to a recorded list (a later migration deleted) is a transition of its own.
        const back = judge({ baseList: appended, headList: released, record: `\`${listHash(entriesOf(appended))}\` → \`${refused.to}\`\n\`${refused.from}\` → \`${refused.to}\``, baseFiles: files, headFiles: files });
        assert.equal(back.ok, false);

        // A released migration edited under an unchanged list: no record can allow it.
        const edited = filesOf({ ...releasedFiles, "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "b9" });
        const verdict = judge({ baseList: released, headList: released, record: `\`${refused.from}\` → \`${refused.from}\``, baseFiles: files, headFiles: edited });
        assert.equal(verdict.ok, false);
        assert.match(verdict.message, /20260101000001_InitialCreate\.cs was changed/u);
    });

    it("expects exactly the two files of every listed migration in its database's folder and both snapshots", () => {
        const { files, unknown } = expectedFiles(entriesOf(released));
        assert.deepEqual([...files].sort(), Object.keys(releasedFiles).sort());
        assert.deepEqual(unknown, []);
        assert.deepEqual(expectedFiles(["Other|20260101000000_A", "Master|InitialCreate", "Master|20260101000000_A"]).unknown, ["Other|20260101000000_A", "Master|InitialCreate"]);
        assert.deepEqual(layoutProblems(listingOf(releasedFiles), entriesOf(released)), []);
    });

    it("finds every file of the migrations folder that is no listed migration's and refuses it whatever the record says", () => {
        const extra = {
            ...releasedFiles,
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs": "x",
            "src/ODC.Web/Migrations/Master/Helpers.cs": "y",
            "src/ODC.Web/Migrations/Organization/trigger.sql": "z",
            "src/ODC.Web/Other/Helpers.cs": "w",
        };
        const stray = layoutProblems(listingOf(extra), entriesOf(released));
        assert.deepEqual(stray, [
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Master/Helpers.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Organization/trigger.sql belongs to no migration of the list",
        ]);

        // The partial class's third file is not one of the migration's two files, so the file comparison alone would
        // not see it (review R5-W01): the gate refuses it, even under a recorded transition.
        const files = filesOf(releasedFiles);
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate"], files, filesOf(extra)), []);
        const from = listHash(entriesOf(released));
        const verdict = judge({ baseList: released, headList: released, record: `\`${from}\` → \`${"c".repeat(64)}\``, baseFiles: files, headFiles: filesOf(extra), headLayout: stray });
        assert.equal(verdict.ok, false);
        assert.match(verdict.message, /20260101000000_InitialCreate\.Extra\.cs/u);
    });

    it("refuses a second model snapshot, an undeclared migration, one in the other database's folder and missing files (review R5-X01)", () => {
        const entries = entriesOf(released);
        // A file named like a snapshot is no snapshot: each database has exactly one, under its context's name.
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs": "h" }), entries), ["src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs belongs to no migration of the list"]);
        // A migration's code the list does not name (its partial class could add to a released one, or run unpinned).
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/20260101000009_Hidden.cs": "u" }), entries), ["src/ODC.Web/Migrations/Master/20260101000009_Hidden.cs belongs to no migration of the list"]);
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/20260101000009_Hidden.Designer.cs": "u" }), entries), ["src/ODC.Web/Migrations/20260101000009_Hidden.Designer.cs belongs to no migration of the list"]);
        // A listed migration in the folder of the other database.
        const moved = { ...releasedFiles };
        delete moved["src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs"];
        moved["src/ODC.Web/Migrations/Master/20260101000001_InitialCreate.cs"] = "b1";
        assert.deepEqual(layoutProblems(listingOf(moved), entries), [
            "src/ODC.Web/Migrations/Master/20260101000001_InitialCreate.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs is missing",
        ]);
        // A designer file or a snapshot that is missing, and an entry of no database of the cabinet.
        const missing = { ...releasedFiles };
        delete missing["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs"];
        delete missing["src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs"];
        assert.deepEqual(layoutProblems(listingOf(missing), [...entries, "Logs|20260101000002_InitialCreate"]), [
            "the list names Logs|20260101000002_InitialCreate, which is no \"<Master|Organization>|<14 digits>_<Name>\" migration of the cabinet",
            "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs is missing",
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs is missing",
        ]);
    });

    it("refuses a squash, recorded or not, once the base holds a release (review R7-X02)", () => {
        const files = filesOf(releasedFiles);
        const squashed = "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n";
        const record = `\`${listHash(entriesOf(released))}\` → \`${listHash(entriesOf(squashed))}\``;
        assert.equal(judge({ baseList: released, headList: squashed, record, baseFiles: files, headFiles: files }).ok, true);

        const refused = judge({ baseList: released, headList: squashed, record, baseFiles: files, headFiles: files, releases: ["v1.0.0"] });
        assert.equal(refused.ok, false);
        assert.match(refused.message, /release v1\.0\.0/u);

        // An edit of a released migration is refused alike; appending stays allowed after a release.
        const edited = filesOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "a9" });
        assert.equal(judge({ baseList: released, headList: released, record, baseFiles: files, headFiles: edited, releases: ["v1.0.0", "v1.1.0"] }).ok, false);
        assert.equal(judge({ baseList: released, headList: `${released}Master|20260102000000_Next\n`, record: "", baseFiles: files, headFiles: files, releases: ["v1.0.0"] }).ok, true);
    });
});

describe("the command", () => {
    /**
     * Runs a test in a throwaway repository and removes it afterwards.
     * @param {(repo: { tree: (files: Record<string, string>) => string, commit: (tree: string, parent?: string) => string, tag: (name: string, commit: string) => void, run: (...args: string[]) => { status: number | null, output: string } }) => void} body The test.
     */
    function inRepository(body) {
        const root = mkdtempSync(join(tmpdir(), "odc-migration-gate-"));
        const git = (...args) => execFileSync("git", ["-c", "core.autocrlf=false", ...args], { cwd: root, encoding: "utf8" }).trim();
        try {
            git("init", "--quiet");
            // The commits of the release tests need an author; the identity is this repository's own.
            git("config", "user.name", "Migration gate self-test");
            git("config", "user.email", "self-test@example.invalid");
            body({
                commit: (tree, parent) => git("commit-tree", tree, ...(parent ? ["-p", parent] : []), "-m", "self-test"),
                tag: (name, commit) => {
                    git("tag", name, commit);
                },
                tree: (files) => {
                    git("rm", "-r", "--cached", "--quiet", "--ignore-unmatch", ".");
                    for (const [path, content] of Object.entries(files)) {
                        mkdirSync(dirname(join(root, path)), { recursive: true });
                        writeFileSync(join(root, path), content);
                        git("add", "--", path);
                    }

                    return git("write-tree");
                },
                run: (...args) => {
                    const result = spawnSync(process.execPath, [gate, ...args], { cwd: root, encoding: "utf8", env: { ...process.env, GITHUB_ACTIONS: "" } });
                    return { status: result.status, output: result.stdout + result.stderr };
                },
            });
        } finally {
            rmSync(root, { recursive: true, force: true });
        }
    }

    /** The files of a repository with the released list. */
    const base = {
        "tests/ODC.UnitTests/Architecture/MigrationList.txt": released,
        "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "class A {}\n",
        "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs": "partial class A {}\n",
        "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "class MasterSnapshot {}\n",
        "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "class B {}\n",
        "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs": "partial class B {}\n",
        "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "class OrganizationSnapshot {}\n",
    };

    /** The files of a squash of the released list. */
    const squash = {
        "tests/ODC.UnitTests/Architecture/MigrationList.txt": "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n",
        "src/ODC.Web/Migrations/Master/20260105000000_InitialCreate.cs": "class A2 {}\n",
        "src/ODC.Web/Migrations/Master/20260105000000_InitialCreate.Designer.cs": "partial class A2 {}\n",
        "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "class MasterSnapshot {}\n",
        "src/ODC.Web/Migrations/Organization/20260105000001_InitialCreate.cs": "class B2 {}\n",
        "src/ODC.Web/Migrations/Organization/20260105000001_InitialCreate.Designer.cs": "partial class B2 {}\n",
        "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "class OrganizationSnapshot {}\n",
    };

    it("passes an appended migration and fails an edited one, an unreadable base and a list that is gone", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const appended = tree({
                ...base,
                "tests/ODC.UnitTests/Architecture/MigrationList.txt": `${released}Master|20260102000000_Next\n`,
                "src/ODC.Web/Migrations/Master/20260102000000_Next.cs": "class C {}\n",
                "src/ODC.Web/Migrations/Master/20260102000000_Next.Designer.cs": "partial class C {}\n",
            });
            assert.equal(run(before, appended).status, 0);

            const edited = tree({ ...base, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "class A { int x; }\n" });
            const verdict = run(before, edited);
            assert.equal(verdict.status, 1, verdict.output);
            assert.match(verdict.output, /20260101000000_InitialCreate\.cs was changed/u);

            assert.equal(run("0123456789abcdef0123456789abcdef01234567", appended).status, 1);
            assert.equal(run(before, tree({ "README.md": "x" })).status, 1);
            assert.equal(run(tree({ "README.md": "x" }), before).status, 0);

            const extra = run(before, tree({ ...base, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs": "partial class A {}\n" }));
            assert.equal(extra.status, 1, extra.output);
            assert.match(extra.output, /belongs to no migration of the list/u);
        });
    });

    it("fails a second model snapshot, an undeclared migration and a missing designer file (review R5-X01)", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            assert.equal(run(before, tree(base)).status, 0);

            // The reviewer's reproduction: both passed the gate (exit 0) when any *ModelSnapshot.cs and any
            // "<14 digits>_Name.cs" counted as a migration's file.
            const snapshot = run(before, tree({ ...base, "src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs": "partial class A { void Up() {} }\n" }));
            assert.equal(snapshot.status, 1, snapshot.output);
            assert.match(snapshot.output, /HelperModelSnapshot\.cs belongs to no migration of the list/u);
            const undeclared = run(before, tree({ ...base, "src/ODC.Web/Migrations/Organization/20260101000002_Hidden.cs": "class Hidden {}\n" }));
            assert.equal(undeclared.status, 1, undeclared.output);
            assert.match(undeclared.output, /20260101000002_Hidden\.cs belongs to no migration of the list/u);

            const missing = { ...base };
            delete missing["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs"];
            const incomplete = run(before, tree(missing));
            assert.equal(incomplete.status, 1, incomplete.output);
            assert.match(incomplete.output, /20260101000000_InitialCreate\.Designer\.cs is missing/u);
        });
    });

    it("passes a squash only with its transition recorded in the head", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const unrecorded = run(before, tree(squash));
            assert.equal(unrecorded.status, 1);
            const transition = /`[0-9a-f]{64}` → `[0-9a-f]{64}`/u.exec(unrecorded.output)?.[0];
            assert.ok(transition, unrecorded.output);
            assert.equal(run(before, tree({ ...squash, "docs/migration-squashes.md": `| 2026-01-05 | squash | ${transition} | why |\n` })).status, 0);
        });
    });

    it("refuses a recorded squash once a release tag v* is among the base's ancestors (review R7-X02)", () => {
        inRepository(({ tree, commit, tag, run }) => {
            const first = commit(tree(base));
            const before = commit(tree({ ...base, "README.md": "x\n" }), first);
            const transition = /`[0-9a-f]{64}` → `[0-9a-f]{64}`/u.exec(run(before, tree(squash)).output)?.[0];
            assert.ok(transition);
            const recorded = { ...squash, "docs/migration-squashes.md": `| 2026-01-05 | squash | ${transition} | why |\n` };
            const head = commit(tree(recorded), before);

            // No release yet (a tag of another pattern, or one on the head only, is none of the base's releases).
            tag("draft-1", first);
            tag("v9.9.9", head);
            const unreleased = run(before, head);
            assert.equal(unreleased.status, 0, unreleased.output);
            assert.match(unreleased.output, /releases the base holds: none/u);

            // A release on an ancestor of the base: the recorded squash is refused, appending still passes.
            tag("v1.0.0", first);
            const released_ = run(before, head);
            assert.equal(released_.status, 1, released_.output);
            assert.match(released_.output, /already holds the release v1\.0\.0/u);
            const appended = commit(tree({
                ...base,
                "README.md": "x\n",
                "tests/ODC.UnitTests/Architecture/MigrationList.txt": `${released}Master|20260102000000_Next\n`,
                "src/ODC.Web/Migrations/Master/20260102000000_Next.cs": "class C {}\n",
                "src/ODC.Web/Migrations/Master/20260102000000_Next.Designer.cs": "partial class C {}\n",
            }), before);
            assert.equal(run(before, appended).status, 0);
        });
    });
});
